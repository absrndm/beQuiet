using System.Security.Cryptography;
using System.Text.Json;

internal sealed record ReleaseUpdate(Version Version, string Digest)
{
    private const string Repo = "absrndm/beQuiet";
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(25),
        MaxResponseContentBufferSize = 16 * 1024 * 1024,
        DefaultRequestHeaders = { { "User-Agent", "beQuiet" } }
    };

    public static async Task<ReleaseUpdate?> Check(Version current)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var json = await Client.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest", timeout.Token)
            .ConfigureAwait(false);
        return Parse(json, current);
    }

    internal static ReleaseUpdate? Parse(string json, Version current)
    {
        using var document = JsonDocument.Parse(json);
        var release = document.RootElement;
        var tag = release.GetProperty("tag_name").GetString();
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()
            || tag == null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version)
            || version.Build < 0 || version.Revision >= 0 || tag != $"v{version}" || version <= current)
            return null;
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() == "beQuiet.exe"
                && asset.TryGetProperty("digest", out var digest) && digest.GetString() is { Length: 71 } hash
                && hash.StartsWith("sha256:", StringComparison.Ordinal) && hash[7..].All(Uri.IsHexDigit))
                return new(version, hash[7..]);
        }
        return null;
    }

    public bool Matches(byte[] bytes) =>
        Digest.Equals(Convert.ToHexString(SHA256.HashData(bytes)), StringComparison.OrdinalIgnoreCase);

    // Probe the actual installation folder without changing permissions or touching the executable.
    public static bool CanStage(string path)
    {
        try
        {
            using var probe = new FileStream($"{path}.{Guid.NewGuid():N}.new", FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    public async Task<byte[]> Download()
    {
        // Only fetch the fixed asset from our own repository over HTTPS.
        var bytes = await Client.GetByteArrayAsync($"https://github.com/{Repo}/releases/download/v{Version}/beQuiet.exe")
            .ConfigureAwait(false);
        if (!Matches(bytes))
            throw new InvalidDataException("Unexpected release digest.");
        return bytes;
    }

    // Windows allows a running image to be renamed. Keep it until the replacement starts.
    public void Replace(string path, byte[] bytes, Action<string> restart)
    {
        if (!Matches(bytes))
            throw new InvalidDataException("Unexpected release digest.");
        var id = Guid.NewGuid().ToString("N");
        var backup = $"{path}.{id}.old";
        var stage = $"{path}.{id}.new";
        using (var output = new FileStream(stage, FileMode.CreateNew))
            output.Write(bytes);
        try
        {
            File.Move(path, backup);
            try
            {
                File.Move(stage, path);
                restart(id);
            }
            catch
            {
                File.Move(backup, path, overwrite: true);
                throw;
            }
        }
        finally { File.Delete(stage); }
    }
}
