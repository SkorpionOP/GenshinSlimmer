using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher.Views;

public partial class SlimmerView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };
    private int _scanId;
    public ObservableCollection<RegionCategoryRow> Rows { get; } = [];

    public SlimmerView()
    {
        InitializeComponent();
        CategoryList.ItemsSource = Rows;
    }

    public async void BindInstall(GameInstallStatus install)
    {
        _install = install;
        int scan = ++_scanId;
        ActionBar.IsEnabled = install.IsValid;
        LblManifestSynced.Text = $"{install.ManifestSyncedCount} synced";
        LblPkgStatus.Text = $"{install.PkgVersionSyncedCount} entries patched";
        if (!install.IsValid)
        {
            Rows.Clear();
            LblTotalActive.Text = "0 MB";
            LblSelectedSize.Text = "(0 MB selected)";
            LblFilesSummary.Text = "No valid game path";
            return;
        }

        try
        {
            var checks = Rows.ToDictionary(r => r.Definition.Id, r => r.IsSelected);
            var (rows, bytes, active, stubs) = await Task.Run(() =>
            {
                var scanned = SlimmerEngine.ScanCategories(install.GamePath, checks.Count > 0 ? checks : null);
                var sizes = scanned.SelectMany(r => r.MatchedFiles).Distinct().Select(f => new FileInfo(f).Length).ToList();
                return (scanned, sizes.Sum(), sizes.Count(s => s > 0), sizes.Count(s => s == 0));
            });
            if (scan != _scanId) return; // a newer rescan superseded this one

            Rows.Clear();
            foreach (var row in rows) Rows.Add(row);
            LblTotalActive.Text = SlimmerEngine.FormatBytes(bytes);
            LblFilesSummary.Text = $"{active} active files / {stubs} stubbed (0 KB)";
            UpdateSelectedTotal();
        }
        catch (Exception ex)
        {
            LblFilesSummary.Text = "Scan failed (see Activity Log)";
            App.Logger.Info($"Category scan failed: {ex}");
        }
    }

    private List<string> SelectedFiles() =>
        Rows.Where(r => r.IsSelected).SelectMany(r => r.MatchedFiles).Distinct().ToList();

    private static long SizeOf(string f) => File.Exists(f) ? new FileInfo(f).Length : 0;

    private void UpdateSelectedTotal() =>
        LblSelectedSize.Text = $"({SlimmerEngine.FormatBytes(SelectedFiles().Sum(SizeOf))} selected)";

    private void Select(Func<RegionCategoryDefinition, bool> rule)
    {
        foreach (var r in Rows) r.IsSelected = rule(r.Definition);
        UpdateSelectedTotal();
    }

    private void RowCheck_Click(object? sender, RoutedEventArgs e) => UpdateSelectedTotal();
    private void BtnPresetBoy_Click(object? sender, RoutedEventArgs e) => Select(d => d.SafePreset || d.Id == "Boy");
    private void BtnPresetGirl_Click(object? sender, RoutedEventArgs e) => Select(d => d.SafePreset || d.Id == "Girl");
    private void BtnPresetNoGender_Click(object? sender, RoutedEventArgs e) => Select(d => d.SafePreset);
    private void BtnSelectAll_Click(object? sender, RoutedEventArgs e) => Select(d => !d.IsGenderOption);
    private void BtnClear_Click(object? sender, RoutedEventArgs e) => Select(_ => false);

    /// <summary>Runs a guarded action with the buttons disabled, then rescans.</summary>
    private async Task RunAsync(string name, Func<string, Task> action)
    {
        if (!_install.IsValid) return;
        if (App.MainWin?.LauncherPage.IsUpdating == true)
        {
            await Dialog.ShowAsync(this, "Update In Progress", "Wait for the update to finish first.");
            return;
        }
        ActionBar.IsEnabled = false;
        string path = _install.GamePath;
        await GameGuard.RunAsync(this, path, name, async () =>
        {
            await action(path);
            App.MainWin?.RefreshAllViews();
        });
        ActionBar.IsEnabled = _install.IsValid;
    }

    private async void BtnStubSelected_Click(object? sender, RoutedEventArgs e) => await RunAsync("Stub & Sync", async path =>
    {
        var active = SelectedFiles().Where(f => SizeOf(f) > 0).ToList();
        if (active.Count > 0)
        {
            string warn = Rows.Any(r => r.Definition.Id == "Snezhnaya73" && r.IsSelected)
                ? "\n\nWARNING: Snezhnaya 7.3 is checked. Finish the 7.3 Archon Quest first." : "";
            if (await Dialog.ShowAsync(this, "Confirm Stub & Manifest Sync",
                    $"Replace {active.Count} files ({SlimmerEngine.FormatBytes(active.Sum(SizeOf))}) with 0 KB stubs and sync the game manifest? Getting them back means downloading them again.{warn}",
                    "Stub & Sync", cancel: "Cancel") != DialogChoice.Primary) return;
        }

        var (count, freed, synced) = await Task.Run(() =>
        {
            var (c, f) = SlimmerEngine.StubFiles(active);
            return (c, f, SlimmerEngine.SyncManifests(path));
        });
        App.Logger.Info($"Stubbed {count} files (freed {SlimmerEngine.FormatBytes(freed)}) and synced {synced} manifest entries.");
        if (count < active.Count)
            await Dialog.ShowAsync(this, "Some Files Were Not Stubbed", $"{active.Count - count} of {active.Count} files could not be changed. Check that you have write access to the game folder.");
    });

    private async void BtnSyncManifest_Click(object? sender, RoutedEventArgs e) => await RunAsync("Manifest Sync", async path =>
    {
        int n = await Task.Run(() => SlimmerEngine.SyncManifests(path));
        App.Logger.Info($"Manifest sync complete: {n} entries synced, stuck downloads cleaned.");
    });

    private async void BtnSyncPkg_Click(object? sender, RoutedEventArgs e) => await RunAsync("pkg_version Sync", async path =>
    {
        var choice = await Dialog.ShowAsync(this, "pkg_version Sync",
            "Register the 0 KB stubs in the local pkg_version file (a backup is kept as pkg_version.bak), or revert to that backup.",
            "Sync pkg_version", "Revert from .bak", "Cancel");
        if (choice == DialogChoice.Primary)
            App.Logger.Info($"Synced {await Task.Run(() => SlimmerEngine.SyncPkgVersion(path))} stubbed entries in pkg_version.");
        else if (choice == DialogChoice.Secondary)
            App.Logger.Info($"Reverted {await Task.Run(() => SlimmerEngine.RestorePkgVersion(path))} entries in pkg_version.");
    });

    private async void BtnUnlock_Click(object? sender, RoutedEventArgs e) => await RunAsync("Restore", async path =>
    {
        // Only stubs are removed: deleting intact cutscenes would just force a pointless re-download.
        var stubs = SelectedFiles().Where(f => File.Exists(f) && SizeOf(f) == 0).ToList();
        if (stubs.Count == 0)
        {
            await Dialog.ShowAsync(this, "Nothing to Restore", "The checked categories contain no 0 KB stubs.");
            return;
        }
        if (await Dialog.ShowAsync(this, "Restore Selected Categories",
                $"Remove {stubs.Count} stubs and restore their original manifest entries? The game then downloads the originals again (or run Yaagl's integrity check).",
                "Remove Stubs & Restore", cancel: "Cancel") != DialogChoice.Primary) return;

        var (manifest, pkg) = await Task.Run(() =>
        {
            foreach (var f in stubs)
            {
                SlimmerEngine.RemoveFileLock(f);
                File.Delete(f);
            }
            var names = stubs.Select(f => Path.GetFileName(f)).ToList();
            return (SlimmerEngine.RestoreManifestEntries(path, names), SlimmerEngine.RestorePkgVersion(path, names));
        });
        App.Logger.Info($"Removed {stubs.Count} stubs, restored {manifest} manifest and {pkg} pkg_version entries.");
    });
}
