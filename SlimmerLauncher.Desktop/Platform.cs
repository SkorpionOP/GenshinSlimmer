using System.Diagnostics;
using System.Reflection;
using SlimmerLauncher.Services;

namespace SlimmerLauncher;

/// <summary>The few things that differ between the Windows and macOS launchers.</summary>
public static class Platform
{
    public static bool IsMac { get; } = OperatingSystem.IsMacOS();

    public static async Task<bool> IsGameRunningAsync()
    {
        if (IsMac) return await YaaglService.IsGameRunningAsync();
        foreach (var name in new[] { "GenshinImpact", "YuanShen" })
        {
            var found = Process.GetProcessesByName(name);
            foreach (var p in found) p.Dispose();
            if (found.Length > 0) return true;
        }
        return false;
    }

    /// <summary>Starts the game (Windows) or opens Yaagl, which has to start it on macOS.</summary>
    public static async Task StartGameAsync(string gamePath)
    {
        if (IsMac)
        {
            if (!await YaaglService.OpenAppAsync(gamePath))
                throw new FileNotFoundException("macOS could not open Yaagl. Make sure \"Yaagl OS\" is in your Applications folder.");
            return;
        }
        string exe = Path.Combine(gamePath, "GenshinImpact.exe");
        if (!File.Exists(exe)) throw new FileNotFoundException($"GenshinImpact.exe is missing from {gamePath}.");
        Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = gamePath, UseShellExecute = true })?.Dispose();
    }

    /// <summary>Creates a desktop shortcut through Windows Script Host and returns its path.</summary>
    public static string CreateDesktopShortcut()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Could not locate SlimmerLauncher.exe.");
        string link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "SlimmerLauncher.lnk");
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        object shell = Activator.CreateInstance(shellType)!;
        try
        {
            object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [link])!;
            void Set(string name, string value) => shortcut.GetType().InvokeMember(name, BindingFlags.SetProperty, null, shortcut, [value]);
            Set("TargetPath", exe);
            Set("WorkingDirectory", Path.GetDirectoryName(exe)!);
            Set("IconLocation", $"{exe},0");
            shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        return link;
    }
}
