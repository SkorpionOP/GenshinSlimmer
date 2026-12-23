using System.Text.Json;

namespace SlimmerLauncher;

/// <summary>Where the app keeps its own files, plus crash-safe reading and writing of them.</summary>
public static class AppData
{
    /// <summary>Tests point this at a temporary folder so they never touch real history.</summary>
    public static string Dir { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher");

    /// <summary>Background work that talks to the network by itself. Tests switch it off.</summary>
    public static bool AllowBackgroundWork { get; set; } = true;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Writes to a temporary file first and swaps it in, so a crash or full disk can't truncate the real one. The previous version stays as .bak.</summary>
    public static void Save<T>(string fileName, T value)
    {
        Directory.CreateDirectory(Dir);
        string path = Path.Combine(Dir, fileName), temp = path + ".tmp";
        using (var fs = File.Create(temp))
        {
            JsonSerializer.Serialize(fs, value, Json);
            fs.Flush(true);
        }
        if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
        else File.Move(temp, path);
    }

    /// <summary>Loads a file, falling back to its .bak. An unreadable file is set aside, never silently overwritten.</summary>
    public static T Load<T>(string fileName, out string? problem) where T : new()
    {
        problem = null;
        string path = Path.Combine(Dir, fileName);
        if (TryRead<T>(path, out var value)) return value!;
        bool damaged = File.Exists(path);
        if (damaged)
        {
            string aside = $"{path}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(path, aside, true);
            problem = $"{fileName} was damaged. A copy was kept as {Path.GetFileName(aside)}.";
        }
        if (TryRead<T>(path + ".bak", out value))
        {
            problem = damaged ? $"{fileName} was damaged, so the previous backup was loaded." : null;
            // Drop the damaged file so the next save doesn't rotate it over the good backup.
            if (damaged) File.Delete(path);
            return value!;
        }
        return new T();
    }

    private static bool TryRead<T>(string path, out T? value)
    {
        value = default;
        try
        {
            if (!File.Exists(path)) return false;
            value = JsonSerializer.Deserialize<T>(File.ReadAllText(path));
            return value != null;
        }
        catch (JsonException) { return false; }
    }
}

/// <summary>Small preferences for the Wishes and Today pages.</summary>
public sealed class CompanionState
{
    public bool AutoSync { get; set; } = true;
    public string Server { get; set; } = "";
    public int Resin { get; set; } = -1; // -1: never entered
    public DateTime ResinAt { get; set; }
    public List<string> RedeemedCodes { get; set; } = [];

    private static CompanionState? _current;
    public static CompanionState Current => _current ??= AppData.Load<CompanionState>("companion.json", out _);

    public void Save()
    {
        try { AppData.Save("companion.json", this); }
        catch (Exception ex) { App.Logger.Info($"Could not save preferences: {ex.Message}"); }
    }
}
