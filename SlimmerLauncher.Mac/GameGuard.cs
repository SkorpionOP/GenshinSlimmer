using System.Diagnostics;
using Avalonia;
using SlimmerLauncher.Services;

namespace SlimmerLauncher;

/// <summary>Wraps every action that writes to the game folder: checks it is safe first, and reports failures instead of crashing.</summary>
public static class GameGuard
{
    public static async Task RunAsync(Visual owner, string gamePath, string actionName, Func<Task> action,
        bool yaaglMustBeClosed = false, bool allowPendingPatch = false)
    {
        try
        {
            if (await WhyBlockedAsync(gamePath, yaaglMustBeClosed, allowPendingPatch) is { } reason)
            {
                App.Logger.Info($"{actionName} blocked: {reason}");
                await Dialog.ShowAsync(owner, $"{actionName} Is Not Safe Right Now", reason);
                return;
            }
            await action();
        }
        catch (Exception ex)
        {
            App.Logger.Info($"{actionName} failed: {ex}");
            string hint = ex is UnauthorizedAccessException
                ? "\n\nmacOS denied access to the game folder. Allow SlimmerLauncher under System Settings > Privacy & Security > Files and Folders (or Full Disk Access)."
                : "";
            await Dialog.ShowAsync(owner, $"{actionName} Failed", ex.Message + hint);
        }
    }

    public static async Task<string?> WhyBlockedAsync(string gamePath, bool yaaglMustBeClosed, bool allowPendingPatch)
    {
        if (await YaaglService.IsGameRunningAsync())
            return "Genshin Impact is running. Close the game first.";
        if (!allowPendingPatch && YaaglService.HasPendingPatch(gamePath))
            return "Yaagl still has some game files swapped out from the last session. Open Yaagl once so it can restore them, quit it, then try again.";
        if (yaaglMustBeClosed && await YaaglService.IsYaaglRunningAsync())
            return "Yaagl is open. Quit it first so both launchers don't write to the game folder at the same time.";
        return null;
    }

    /// <summary>Keeps the Mac from idle-sleeping during a long download. The child exits with us even if we crash.</summary>
    public static IDisposable? PreventSleep()
    {
        if (!OperatingSystem.IsMacOS()) return null;
        try
        {
            var p = Process.Start(new ProcessStartInfo("/usr/bin/caffeinate")
            {
                ArgumentList = { "-i", "-w", Environment.ProcessId.ToString() },
                UseShellExecute = false
            });
            return p == null ? null : new KillOnDispose(p);
        }
        catch { return null; }
    }

    private sealed class KillOnDispose(Process process) : IDisposable
    {
        public void Dispose()
        {
            try { process.Kill(); } catch { }
            process.Dispose();
        }
    }

    /// <summary>Opens a folder in Finder or a link in the default browser.</summary>
    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { App.Logger.Info($"Could not open {target}: {ex.Message}"); }
    }
}
