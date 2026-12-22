using System.Diagnostics;
using Avalonia;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher;

/// <summary>Wraps every action that writes to the game folder: checks it is safe first, and reports failures instead of crashing.</summary>
public static class GameGuard
{
    private static bool _busy; // UI thread only

    public static async Task RunAsync(Visual owner, string gamePath, string actionName, Func<Task> action,
        bool yaaglMustBeClosed = false, bool allowPendingPatch = false)
    {
        if (_busy)
        {
            await Dialog.ShowAsync(owner, $"Can't {actionName} right now", "Another task is still running. Wait for it to finish first.");
            return;
        }
        _busy = true;
        try
        {
            if (await WhyBlockedAsync(gamePath, yaaglMustBeClosed, allowPendingPatch) is { } reason)
            {
                App.Logger.Info($"{actionName} blocked: {reason}");
                await Dialog.ShowAsync(owner, $"Can't {actionName} right now", reason);
                return;
            }
            await action();
        }
        catch (Exception ex)
        {
            App.Logger.Info($"{actionName} failed: {ex}");
            string hint = ex is UnauthorizedAccessException && Platform.IsMac
                ? "\n\nmacOS denied access to the game folder. Allow SlimmerLauncher under System Settings > Privacy & Security > Files and Folders (or Full Disk Access)."
                : "";
            await Dialog.ShowAsync(owner, $"Couldn't {actionName}", ex.Message + hint);
        }
        finally { _busy = false; }
    }

    public static async Task<string?> WhyBlockedAsync(string gamePath, bool yaaglMustBeClosed, bool allowPendingPatch)
    {
        if (await Platform.IsGameRunningAsync())
            return "Genshin Impact is running. Close the game first.";
        if (Platform.IsMac && !allowPendingPatch && YaaglService.HasPendingPatch(gamePath))
            return "Yaagl still has some game files swapped out from the last session. Open Yaagl once so it can restore them, quit it, then try again.";
        if (yaaglMustBeClosed && await YaaglService.IsYaaglRunningAsync())
            return "Yaagl is open. Quit it first so both launchers don't write to the game folder at the same time.";
        return null;
    }

    /// <summary>Stops an update that would fill the disk. Every changed file is staged in full before it replaces the old one.</summary>
    public static void RequireFreeSpace(string gamePath, UpdatePlan plan)
    {
        long needed = plan.Operations.Where(o => o.OperationKind is "Patch" or "DownloadOver").Sum(o => o.TargetSize);
        string staging = Path.Combine(gamePath, "_slimmer_staging");
        if (Directory.Exists(staging)) needed -= new DirectoryInfo(staging).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); // resuming
        needed = Math.Max(needed, 0) + (1L << 30);
        long free = new DriveInfo(Path.GetFullPath(gamePath)).AvailableFreeSpace;
        if (free < needed)
            throw new IOException($"This update needs about {SlimmerEngine.FormatBytes(needed)} of free space while it runs, and the drive has {SlimmerEngine.FormatBytes(free)}. Free up space and try again.");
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
