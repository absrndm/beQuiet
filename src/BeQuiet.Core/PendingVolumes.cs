using System.Text.Json;

// Remembers the original volume of each lowered player until it is restored. The file only outlives
// the dictation after a forced end or a failed restore, and lets the next run finish the job.
internal sealed class PendingVolumes
{
    internal sealed record Entry(float Original, float Lowered);

    public static readonly string DefaultPath = Path.Combine(Path.GetDirectoryName(SettingsFile.DefaultPath)!, "pending.json");
    private const float Tolerance = 0.005f;
    private readonly string? path;
    private readonly Dictionary<string, Entry> entries = [];

    // Without a path, the volumes are only kept in memory.
    public PendingVolumes(string? path = null)
    {
        this.path = path;
        if (path is null)
            return;
        try
        {
            foreach (var (appId, entry) in JsonSerializer.Deserialize<Dictionary<string, Entry?>>(File.ReadAllText(path)) ?? [])
                if (entry is { Original: <= 1, Lowered: >= 0 } && entry.Lowered < entry.Original)
                    entries[appId] = entry;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Without a readable file there is nothing to recover.
        }
    }

    public bool Any => entries.Count > 0;

    // Returns the original volume only if the player is still where beQuiet left it. Otherwise someone
    // moved it, so that value stays and the original is forgotten.
    public float? OriginalOf(string appId, float current)
    {
        if (!entries.TryGetValue(appId, out var entry))
            return null;
        if (Math.Abs(current - entry.Lowered) <= Tolerance)
            return entry.Original;
        Forget(appId);
        return null;
    }

    public void Remember(string appId, float original, float lowered)
    {
        var entry = new Entry(original, lowered);
        if (entries.GetValueOrDefault(appId) == entry)
            return;
        entries[appId] = entry;
        Save();
    }

    public void Forget(string appId)
    {
        if (entries.Remove(appId))
            Save();
    }

    private void Save()
    {
        if (path is null)
            return;
        try
        {
            if (!Any)
            {
                File.Delete(path);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var draft = path + ".new";
            using (var stream = File.Create(draft))
            {
                JsonSerializer.Serialize(stream, entries);
                // A power cut is one of the reasons to have this file.
                stream.Flush(flushToDisk: true);
            }
            File.Move(draft, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Dictation works the same without the file. Only the recovery is lost.
        }
    }
}
