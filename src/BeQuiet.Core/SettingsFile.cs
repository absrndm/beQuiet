using System.Text.Json;

// Keeps the settings in a small JSON file in the user's local app data.
internal static class SettingsFile
{
    public static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "beQuiet", "settings.json");
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    // A missing or damaged file gives the defaults, and values outside the limits are adjusted.
    public static DictationSettings Load(string path)
    {
        try
        {
            return (JsonSerializer.Deserialize<DictationSettings>(File.ReadAllText(path), Options) ?? new()).WithinLimits();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    // Writes a separate file first, so an interrupted save never damages the current one.
    public static void Save(string path, DictationSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var draft = path + ".new";
        File.WriteAllText(draft, JsonSerializer.Serialize(settings, Options));
        File.Move(draft, path, overwrite: true);
    }
}
