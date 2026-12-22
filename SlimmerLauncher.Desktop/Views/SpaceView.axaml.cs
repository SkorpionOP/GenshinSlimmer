using Avalonia.Controls;
using Avalonia.Interactivity;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher.Views;

public partial class SpaceView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };
    private IReadOnlyList<SpaceRow> _rows = [];
    private IReadOnlyList<Share> _shares = [];
    private bool _settingTraveler;

    public SpaceView()
    {
        InitializeComponent();
        MenuCompress.IsVisible = !Platform.IsMac;
        Traveler.SelectedIndex = 0;
        Traveler.SelectionChanged += (_, _) => { if (!_settingTraveler) ApplyTraveler(); };
        UpdateSummary();
    }

    /// <summary>Ticks to keep across a rescan, or null before the first scan (which uses the safe defaults).</summary>
    public IReadOnlyDictionary<string, bool>? CurrentSelection() =>
        _rows.Count == 0 ? null : _rows.ToDictionary(r => r.Definition.Id, r => r.IsSelected);

    public void Bind(GameInstallStatus install, StorageScan? scan)
    {
        _install = install;
        _rows = scan?.Rows ?? [];
        List.ItemsSource = _rows.Where(r => !r.Definition.IsGenderOption).ToList(); // those two follow the Traveler switch
        _shares = scan?.Shares ?? [];
        UpdateSummary();
    }

    private List<string> SelectedFiles() =>
        _rows.SelectMany(r => r.SelectedFiles()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private void UpdateSummary()
    {
        var files = SelectedFiles();
        long bytes = files.Sum(StorageScan.SizeOf);
        BtnRemove.IsEnabled = bytes > 0;
        BtnRemove.Content = bytes > 0 ? $"Remove {SlimmerEngine.FormatBytes(bytes)}" : "Nothing to remove";
        BtnRecommended.IsEnabled = BtnMore.IsEnabled = Traveler.IsEnabled = _install.IsValid;
        LblSummary.Text = !_install.IsValid ? "Choose the game folder on the Play tab first."
            : files.Count == 0 ? "Tick what you want to remove."
            : bytes == 0 ? "Everything you ticked is already removed."
            : $"{files.Count(f => StorageScan.SizeOf(f) > 0)} files selected";

        LblFreed.Text = bytes > 0 ? SlimmerEngine.FormatBytes(bytes) : "0 GB";
        var picked = _rows.Where(r => r.IsSelected).Select(r => r.Name).ToHashSet();
        Freed.Shares = _shares.Select(s => s with { Dim = !picked.Contains(s.Label) }).ToList();

        // Mirror the two Traveler rows in the switch above the list.
        bool Ticked(string id) => _rows.Any(r => r.Definition.Id == id && r.IsSelected);
        _settingTraveler = true;
        if (_rows.Count > 0) Traveler.SelectedIndex = (Ticked("Girl"), Ticked("Boy")) switch { (true, false) => 1, (false, true) => 2, (false, false) => 0, _ => -1 };
        _settingTraveler = false;
        var other = _rows.FirstOrDefault(r => r.Definition.Id == (Traveler.SelectedIndex switch { 1 => "Girl", 2 => "Boy", _ => "" }));
        LblTraveler.Text = other == null ? "Cutscenes with either Traveler are kept." : $"{other.Name} go too, in every nation.";
    }

    private void ApplyTraveler()
    {
        foreach (var r in _rows)
        {
            if (r.Definition.Id == "Girl") r.IsSelected = Traveler.SelectedIndex == 1;
            if (r.Definition.Id == "Boy") r.IsSelected = Traveler.SelectedIndex == 2;
        }
        UpdateSummary();
    }

    private void Row_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SpaceRow row }) row.SyncQuestsFromRow();
        UpdateSummary();
    }

    private void Quest_Click(object? sender, RoutedEventArgs e)
    {
        foreach (var r in _rows) r.SyncRowFromQuests();
        UpdateSummary();
    }

    private void BtnRecommended_Click(object? sender, RoutedEventArgs e)
    {
        foreach (var r in _rows.Where(r => !r.Definition.IsGenderOption))
        {
            r.IsSelected = r.Definition.SafePreset;
            r.SyncQuestsFromRow();
        }
        UpdateSummary();
    }

    private void MenuClear_Click(object? sender, RoutedEventArgs e)
    {
        foreach (var r in _rows)
        {
            r.IsSelected = false;
            r.SyncQuestsFromRow();
        }
        UpdateSummary();
    }

    /// <summary>Runs a guarded action with the page disabled, then rescans.</summary>
    private async Task RunAsync(string name, Func<string, Task> action)
    {
        if (!_install.IsValid) return;
        if (App.MainWin?.PlayPage.IsUpdating == true)
        {
            await Dialog.ShowAsync(this, "An update is running", "Wait for it to finish first.");
            return;
        }
        IsEnabled = false;
        string path = _install.GamePath;
        await GameGuard.RunAsync(this, path, name, () => action(path));
        IsEnabled = true;
        App.MainWin?.RefreshAll();
    }

    private async void BtnRemove_Click(object? sender, RoutedEventArgs e) => await RunAsync("remove files", async path =>
    {
        var files = SelectedFiles().Where(f => StorageScan.SizeOf(f) > 0).ToList();
        string warn = _rows.Any(r => r.IsSelected && r.Definition.IsWarning)
            ? "\n\nSnezhnaya 7.3 is ticked. Its story videos will be blank if you haven't finished the 7.3 Archon Quest." : "";
        if (await Dialog.ShowAsync(this, $"Remove {SlimmerEngine.FormatBytes(files.Sum(StorageScan.SizeOf))}?",
                $"{files.Count} files are replaced with empty ones, and the game is told to expect that. To get them back you have to download them again.{warn}",
                "Remove", cancel: "Cancel") != DialogChoice.Primary) return;

        var (count, freed, synced) = await Task.Run(() =>
        {
            var (c, f) = SlimmerEngine.StubFiles(files);
            return (c, f, SlimmerEngine.SyncManifests(path));
        });
        App.Logger.Info($"Removed {count} files ({SlimmerEngine.FormatBytes(freed)}). {synced} removed files are protected.");
        if (count < files.Count)
            await Dialog.ShowAsync(this, "Some files are still there", $"{files.Count - count} of {files.Count} files could not be changed. Check that you can write to the game folder.");
    });

    private async void MenuRestore_Click(object? sender, RoutedEventArgs e) => await RunAsync("restore files", async path =>
    {
        // Only empty files are touched: deleting intact cutscenes would just force a pointless download.
        var removed = SelectedFiles().Where(f => File.Exists(f) && StorageScan.SizeOf(f) == 0).ToList();
        if (removed.Count == 0)
        {
            await Dialog.ShowAsync(this, "Nothing to restore", "None of the ticked categories has removed files.");
            return;
        }
        string how = Platform.IsMac ? "Yaagl's integrity check" : "HoYoPlay's repair";
        if (await Dialog.ShowAsync(this, $"Restore {removed.Count} files?", $"The game downloads the originals the next time it checks its files. You can also run {how}.",
                "Restore", cancel: "Cancel") != DialogChoice.Primary) return;

        await Task.Run(() =>
        {
            foreach (var f in removed)
            {
                SlimmerEngine.RemoveFileLock(f);
                File.Delete(f);
            }
            var names = removed.Select(f => Path.GetFileName(f)).ToList();
            SlimmerEngine.RestoreManifestEntries(path, names);
            SlimmerEngine.RestorePkgVersion(path, names);
        });
        App.Logger.Info($"Restored {removed.Count} files to the game's download list.");
    });

    private async void MenuSync_Click(object? sender, RoutedEventArgs e) => await RunAsync("repair protection", async path =>
    {
        int n = await Task.Run(() => SlimmerEngine.SyncManifests(path));
        App.Logger.Info($"Protection repaired for {n} removed files.");
        await Dialog.ShowAsync(this, "Protection repaired", $"{n} removed files are registered with the game, and unfinished downloads were cleared.");
    });

    private async void MenuPkg_Click(object? sender, RoutedEventArgs e) => await RunAsync("update pkg_version", async path =>
    {
        int n = await Task.Run(() => SlimmerEngine.SyncPkgVersion(path));
        App.Logger.Info($"Marked {n} removed files in pkg_version (backup: pkg_version.bak).");
        await Dialog.ShowAsync(this, "Removed files hidden", $"{n} files are marked as empty in pkg_version. A launcher that reads this local list won't report them as damaged.");
    });

    private async void MenuPkgUndo_Click(object? sender, RoutedEventArgs e) => await RunAsync("restore pkg_version", async path =>
    {
        int n = await Task.Run(() => SlimmerEngine.RestorePkgVersion(path));
        App.Logger.Info($"Restored {n} entries in pkg_version.");
        await Dialog.ShowAsync(this, "pkg_version restored", $"{n} entries are back to their original values.");
    });

    private async void MenuCompress_Click(object? sender, RoutedEventArgs e) => await RunAsync("compress the game", async path =>
    {
        if (await Dialog.ShowAsync(this, "Compress game files?", "Windows compresses the whole game folder in a separate console window. This can take 10 to 30 minutes.",
                "Compress", cancel: "Cancel") != DialogChoice.Primary) return;
        SlimmerEngine.LaunchLzxCompressionWindow(path);
        App.Logger.Info("Started NTFS compression.");
    });
}
