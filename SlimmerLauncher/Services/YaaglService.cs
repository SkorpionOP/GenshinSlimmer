using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SlimmerLauncher.Services;

/// <summary>
/// Everything that knows about Yaagl (Yet Another Anime Game Launcher), which runs the Windows client on macOS through Wine.
/// Yaagl keeps its state in "~/Library/Application Support/Yaagl OS":
///   .storage/game_install_dir.neustorage   selected game folder (plain text)
///   .storage/patched.neustorage            present while Yaagl has game files swapped out
///   wineprefix/                            the Wine prefix (registry + AppData)
///   sidecar/hpatchz/hpatchz                native macOS HDiffPatch binary
/// </summary>
public static class YaaglService
{
    // Global build first, then the universal build, then anything else (validated by the caller).
    private static readonly string[] PreferredNames = ["Yaagl OS", "Yaagl Uni", "Yaagl"];

    /// <summary>Overridable so tests can point at a temporary folder.</summary>
    public static string SupportRoot { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");

    public static IEnumerable<string> DataDirs()
    {
        var found = PreferredNames.Select(n => Path.Combine(SupportRoot, n)).Where(Directory.Exists).ToList();
        try
        {
            foreach (var d in Directory.EnumerateDirectories(SupportRoot, "Yaagl*").OrderBy(d => d, StringComparer.Ordinal))
            {
                if (!found.Contains(d, StringComparer.OrdinalIgnoreCase)) found.Add(d);
            }
        }
        catch { }
        return found;
    }

    public static string? ReadKey(string dataDir, string key)
    {
        try
        {
            var p = Path.Combine(dataDir, ".storage", key + ".neustorage");
            return File.Exists(p) ? File.ReadAllText(p).Trim() : null;
        }
        catch { return null; }
    }

    public static string? FindGamePath() =>
        DataDirs().Select(d => ReadKey(d, "game_install_dir")).FirstOrDefault(GameLocatorService.IsValidGameDirectory);

    /// <summary>The Yaagl data folder whose selected game is <paramref name="gamePath"/>, or null.</summary>
    public static string? DataDirFor(string gamePath)
    {
        static string Norm(string p) => Path.TrimEndingDirectorySeparator(p.Trim());
        return DataDirs().FirstOrDefault(d =>
            ReadKey(d, "game_install_dir") is { Length: > 0 } dir &&
            string.Equals(Norm(dir), Norm(gamePath), StringComparison.OrdinalIgnoreCase));
    }

    public static string? FindInfoTxt(string gamePath)
    {
        if (DataDirFor(gamePath) is not { } data) return null;
        var users = Path.Combine(data, "wineprefix", "drive_c", "users");
        if (!Directory.Exists(users)) return null;
        return Directory.EnumerateDirectories(users)
            .Select(u => Path.Combine(u, "AppData", "LocalLow", "miHoYo", "Genshin Impact", "info.txt"))
            .Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    public static string? FindHPatchZ(string gamePath)
    {
        var dirs = DataDirs();
        if (DataDirFor(gamePath) is { } own) dirs = dirs.Prepend(own);
        return dirs.Select(d => Path.Combine(d, "sidecar", "hpatchz", "hpatchz")).FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Updates ResourceRevision in the Wine prefix registry. Like the Windows version, it only changes a value the game
    /// already created. Callers must make sure the game is closed: a live wineserver rewrites user.reg on exit.
    /// </summary>
    public static bool SetResourceRevision(string gamePath, int revision)
    {
        if (DataDirFor(gamePath) is not { } data) return false;
        var reg = Path.Combine(data, "wineprefix", "user.reg");
        if (!File.Exists(reg)) return false;

        var text = File.ReadAllText(reg, Encoding.Latin1); // byte-preserving
        var section = Regex.Match(text, @"^\[Software\\\\miHoYo\\\\Genshin Impact\][^\n]*\n(?:(?!\[)[^\n]*(?:\n|\z))*",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!section.Success) return false;

        var updated = Regex.Replace(section.Value, "(\"ResourceRevision_h3026549052\"=dword:)[0-9a-fA-F]{8}", $"${{1}}{revision:x8}");
        if (updated == section.Value) return false;

        var tmp = reg + ".slimmer.tmp";
        File.WriteAllText(tmp, text[..section.Index] + updated + text[(section.Index + section.Length)..], Encoding.Latin1);
        File.Move(tmp, reg, true);
        return true;
    }

    /// <summary>
    /// While the game runs, Yaagl renames some game files to *.bak and moves them back afterwards. Updating during that
    /// window would let Yaagl restore old files over new ones, so this blocks every operation that writes to the game.
    /// </summary>
    public static bool HasPendingPatch(string gamePath) =>
        DataDirFor(gamePath) is { } data && ReadKey(data, "patched") == "1";

    public static Task<bool> IsGameRunningAsync() => PgrepAsync("-f", @"(GenshinImpact|YuanShen)\.exe");

    public static Task<bool> IsYaaglRunningAsync() => PgrepAsync("-x", "Yaagl");

    private static async Task<bool> PgrepAsync(string mode, string pattern)
    {
        if (!OperatingSystem.IsMacOS()) return false;
        using var p = Process.Start(new ProcessStartInfo("/usr/bin/pgrep")
        {
            ArgumentList = { mode, pattern },
            RedirectStandardOutput = true,
            UseShellExecute = false
        })!;
        await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return p.ExitCode == 0;
    }

    /// <summary>Opens the Yaagl app that owns this game. Returns false when macOS cannot find it.</summary>
    public static async Task<bool> OpenAppAsync(string gamePath)
    {
        var name = Path.GetFileName(DataDirFor(gamePath) ?? DataDirs().FirstOrDefault() ?? "Yaagl OS");
        using var p = Process.Start(new ProcessStartInfo("/usr/bin/open")
        {
            ArgumentList = { "-a", name },
            UseShellExecute = false
        })!;
        await p.WaitForExitAsync();
        return p.ExitCode == 0;
    }
}
