using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher.Views;

public partial class PlayView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };
    private SophonBranchDescriptor? _branch; // the update on offer, if any
    private UpdatePlan? _plan;
    private CancellationTokenSource? _updateCts;
    private StorageScan? _storage;
    private bool _checking, _launching, _gameRunning, _polling;

    public bool IsUpdating => _updateCts != null;

    public PlayView()
    {
        InitializeComponent();
        LblTip.Text = Platform.IsMac
            ? "Good news for Mac users: update right here in SlimmerLauncher instead of Yaagl, then press Play in Yaagl. Yaagl's own update/repair would redownload removed cutscenes."
            : "Update right here in SlimmerLauncher instead of HoYoPlay. HoYoPlay's own update and repair would redownload removed cutscenes.";

        Halo.Hovered += ShowShare;
        Halo.PointerPressed += (_, _) => App.MainWin?.ShowPage(1);

        var (_, gender, skipUgc) = GameLocatorService.LoadSavedSettings();
        CmbTraveler.SelectedIndex = (int)gender;
        ChkSkipUgc.IsChecked = skipUgc;
        CmbTraveler.SelectionChanged += (_, _) => OnOptionChanged();
        ChkSkipUgc.IsCheckedChanged += (_, _) => OnOptionChanged();

        var poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        poll.Tick += (_, _) => _ = PollGameAsync();
        AttachedToVisualTree += (_, _) => { poll.Start(); _ = PollGameAsync(); };
        DetachedFromVisualTree += (_, _) => poll.Stop();
    }

    public async void BindInstall(GameInstallStatus install)
    {
        _install = install;
        _branch = null;
        _plan = null;
        LblVersion.Text = install.IsValid ? $"Version {install.GameVersion}" : "Game folder not found";
        VersionDot.Fill = Avalonia.Media.Brush.Parse(install.IsValid ? "#2C7A5B" : "#B8253E");
        LblHint.Text = install.IsValid ? "Checking for updates..."
            : Platform.IsMac ? "Install the game with Yaagl first, or choose the folder that contains GenshinImpact.exe."
            : "Choose the folder that contains GenshinImpact.exe.";
        Refresh();
        if (!install.IsValid) return;

        string hint = Platform.IsMac && YaaglService.DataDirFor(install.GamePath) == null
            ? " Yaagl is set to a different folder, so it won't start this copy." : "";
        try
        {
            var (main, pre) = await SophonUpdaterService.FetchGameBranchesAsync();
            if (!ReferenceEquals(install, _install)) return;
            _branch = install.GameVersion != main.Tag ? main : pre;
            VersionDot.Fill = Avalonia.Media.Brush.Parse(_branch == null || _branch.IsPreDownload ? "#2C7A5B" : "#C89340");
            LblHint.Text = (_branch == null ? "Up to date." : _branch.IsPreDownload ? $"Up to date. {_branch.Tag} can be downloaded early." : $"Version {_branch.Tag} is available.") + hint;
            App.Logger.Info($"Installed {install.GameVersion}, latest {main.Tag}" + (pre != null ? $", early download {pre.Tag}" : ""));
        }
        catch (Exception ex)
        {
            if (!ReferenceEquals(install, _install)) return;
            LblHint.Text = "Couldn't reach the update server. You can still play." + hint;
            App.Logger.Info($"Update check failed: {ex.Message}");
        }
        ShowOffer();
        Refresh();
    }

    public void BindStorage(StorageScan? s)
    {
        PnlStorage.IsVisible = s != null;
        if (s == null)
        {
            Halo.Shares = null;
            StorageBar.Shares = null;
            return;
        }
        _storage = s;
        ShowShare(null);
        Halo.Shares = s.Shares;
        StorageBar.Shares = s.Shares;
        Halo.Sweep();
    }

    /// <summary>Describes the arc under the pointer, or the whole ring.</summary>
    private void ShowShare(Share? share)
    {
        if (_storage is not { } s) return;
        string removedWord = s.RemovedFiles == 1 ? "1 file" : $"{s.RemovedFiles} files";
        Dot.Fill = share?.Brush ?? Avalonia.Media.Brush.Parse("#C89340");
        LblStorage.Text = share != null ? SlimmerEngine.FormatBytes(share.Bytes) : s.ActiveBytes > 0 ? SlimmerEngine.FormatBytes(s.ActiveBytes) : "All clear";
        LblStorageDetail.Text = share != null ? share.Label
            : s.ActiveBytes == 0 ? $"{removedWord} removed"
            : s.RemovedFiles > 0 ? $"can go, {removedWord} already removed" : "of videos and audio can go";
    }

    private void ShowOffer()
    {
        PnlUpdate.IsVisible = _branch != null;
        PnlProgress.IsVisible = false;
        if (_branch == null) return;
        LblUpdateTitle.Text = _branch.IsPreDownload ? $"Download {_branch.Tag} early" : $"Update to {_branch.Tag}";
        LblUpdateDetail.Text = "Downloads only what changed and leaves removed files removed.";
        BtnUpdate.Content = "Check download size";
    }

    private void OnOptionChanged()
    {
        if (!_install.IsValid) return;
        GameLocatorService.SaveSettings(_install.GamePath, (GenderSkipMode)CmbTraveler.SelectedIndex, ChkSkipUgc.IsChecked == true);
        if (_plan == null || IsUpdating) return;
        _plan = null; // its size depends on these options
        ShowOffer();
    }

    private async void BtnUpdate_Click(object? sender, RoutedEventArgs e)
    {
        if (_branch == null || IsUpdating || _checking) return;
        if (_plan is not { } plan)
        {
            await CheckSizeAsync(_branch);
            return;
        }
        await GameGuard.RunAsync(this, _install.GamePath, "update", async () =>
        {
            GameGuard.RequireFreeSpace(_install.GamePath, plan);
            await RunUpdateAsync(plan);
        }, yaaglMustBeClosed: true);
        Refresh();
    }

    private async Task CheckSizeAsync(SophonBranchDescriptor branch)
    {
        _checking = true;
        Refresh();
        LblUpdateDetail.Text = "Comparing your files with the new version. This can take a few minutes...";
        try
        {
            var plan = await SophonUpdaterService.BuildUpdatePlanAsync(_install, branch, (GenderSkipMode)CmbTraveler.SelectedIndex, ChkSkipUgc.IsChecked == true);
            if (!ReferenceEquals(branch, _branch)) return; // the install was rescanned meanwhile
            _plan = plan;
            string size = SlimmerEngine.FormatBytes(plan.TotalDownloadBytes), skipped = SlimmerEngine.FormatBytes(plan.SavedStubBytes + plan.SavedGenderBytes);
            LblUpdateDetail.Text = $"{plan.PatchCount} files to patch and {plan.NewFileCount} to download. Skips {skipped} you don't need.";
            BtnUpdate.Content = $"Download {size}";
            App.Logger.Info($"Update {plan.CurrentVersion} to {plan.TargetVersion}: {size} to download, {skipped} skipped.");
        }
        catch (Exception ex)
        {
            LblUpdateDetail.Text = $"Couldn't check the update: {ex.Message}";
            App.Logger.Info($"Update check error: {ex}");
        }
        finally
        {
            _checking = false;
            Refresh();
        }
    }

    private async Task RunUpdateAsync(UpdatePlan plan)
    {
        _updateCts = new CancellationTokenSource();
        PnlProgress.IsVisible = true;
        ProgUpdate.Value = 0;
        LblProgress.Text = "Starting...";
        LblSpeed.Text = "";
        Refresh();
        bool done = false;
        try
        {
            using var awake = GameGuard.PreventSleep();
            App.Logger.Info($"Updating {plan.CurrentVersion} to {plan.TargetVersion}...");
            await SophonUpdaterService.ExecuteUpdatePlanAsync(_install, plan, new Progress<UpdateProgressReport>(ShowProgress), App.Logger.Info, _updateCts.Token);
            done = true;
        }
        catch (OperationCanceledException)
        {
            LblProgress.Text = "Cancelled. Finished files are kept, so you can resume later.";
            App.Logger.Info("Update cancelled.");
        }
        catch
        {
            LblProgress.Text = "The update stopped. Finished files are kept, so you can try again.";
            throw;
        }
        finally
        {
            _updateCts.Dispose();
            _updateCts = null;
            LblSpeed.Text = "";
            Refresh();
        }
        if (!done) return;

        App.MainWin?.RefreshAll();
        await Dialog.ShowAsync(this, plan.IsPreDownload ? $"{plan.TargetVersion} is ready" : $"Updated to {plan.TargetVersion}", plan.IsPreDownload
            ? "Come back on release day and update again to apply it."
            : "Press Play to start. If the game begins a large download at the login door, close it and use the Hotfixes tab.");
    }

    private void ShowProgress(UpdateProgressReport r)
    {
        if (!IsUpdating) return; // late report after completion or cancel
        if (r.Stage.StartsWith("Applying"))
        {
            BtnCancel.IsEnabled = false; // files are being swapped; this part always finishes
            ProgUpdate.Value = 100;
            LblProgress.Text = "Putting the new files in place. Keep SlimmerLauncher open.";
            LblSpeed.Text = "";
            return;
        }
        ProgUpdate.Value = r.TotalBytesToDownload > 0 ? Math.Clamp(100.0 * r.BytesDownloaded / r.TotalBytesToDownload, 0, 100) : 0;
        LblProgress.Text = $"{r.CompletedItems} of {r.TotalItems} files. {Path.GetFileName(r.CurrentFile)}";
        string text = $"{SlimmerEngine.FormatBytes(r.BytesDownloaded)} of {SlimmerEngine.FormatBytes(r.TotalBytesToDownload)}";
        if (r.SpeedBytesPerSec > 50 * 1024 && r.TotalBytesToDownload > r.BytesDownloaded)
        {
            var left = TimeSpan.FromSeconds((r.TotalBytesToDownload - r.BytesDownloaded) / r.SpeedBytesPerSec);
            text += $", {r.SpeedBytesPerSec / (1024.0 * 1024.0):F1} MB/s, " + (left.TotalHours >= 1 ? $"{(int)left.TotalHours} h {left.Minutes} min left" : left.TotalMinutes >= 1 ? $"{(int)left.TotalMinutes} min left" : "less than a minute left");
        }
        LblSpeed.Text = text;
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e)
    {
        _updateCts?.Cancel();
        BtnCancel.IsEnabled = false;
    }

    private async Task PollGameAsync()
    {
        if (_polling) return;
        _polling = true;
        try
        {
            bool running = await Platform.IsGameRunningAsync();
            if (running == _gameRunning) return;
            _gameRunning = running;
            Refresh();
        }
        catch { }
        finally { _polling = false; }
    }

    private void Refresh()
    {
        BtnPlay.IsVisible = _install.IsValid;
        BtnChoose.IsVisible = !_install.IsValid;
        BtnPlay.IsEnabled = !IsUpdating && !_gameRunning && !_launching;
        BtnPlay.Content = _gameRunning ? "Game is running" : Platform.IsMac ? "Play in Yaagl" : "Play";
        if (_branch == null && !IsUpdating) PnlUpdate.IsVisible = false;
        BtnUpdate.IsVisible = !IsUpdating;
        BtnUpdate.IsEnabled = !_checking && !_gameRunning;
        BtnCancel.IsVisible = BtnCancel.IsEnabled = IsUpdating;
        PnlOptions.IsVisible = !IsUpdating;
        PnlOptions.IsEnabled = !_checking;
    }

    private async void BtnPlay_Click(object? sender, RoutedEventArgs e)
    {
        string path = _install.GamePath;
        string hint = LblHint.Text ?? "";
        _launching = true;
        Refresh();
        await GameGuard.RunAsync(this, path, "start the game", async () =>
        {
            await ProtectRemovedFilesAsync(path);
            await Platform.StartGameAsync(path);
            App.Logger.Info(Platform.IsMac ? "Opened Yaagl." : "Started the game.");
        }, allowPendingPatch: true);
        LblHint.Text = hint;
        _launching = false;
        Refresh();
    }

    /// <summary>
    /// Keeps the game from downloading removed files again at the login door: re-registers every one in the game's manifests
    /// and offers to sync a silent hotfix revision. Does nothing on an install where nothing was removed.
    /// </summary>
    private async Task ProtectRemovedFilesAsync(string path)
    {
        if (Platform.IsMac && YaaglService.HasPendingPatch(path)) return; // Yaagl restores its own files first
        if (!await Task.Run(() => SlimmerEngine.GetStubbedFileMap(path).FileNames.Count > 0)) return;

        LblHint.Text = "Protecting removed files...";
        // Must run before SyncManifests, which clears the cache_versions_* files this can recover a revision from.
        var live = await Task.Run(() => DispatchRevisionService.FetchLiveRevisionsAsync(path));
        var local = GameLocatorService.InspectInstall(path);
        if (live.Success && (live.ResRevision != local.LocalResRevision || live.ResRevision != local.LocalResRevisionEternal))
        {
            var choice = await Dialog.ShowAsync(this, "A hotfix is out",
                $"The server moved from revision {local.LocalResRevision} to {live.ResRevision}. Sync now so the game doesn't download removed files again?",
                "Sync and play", cancel: "Play without syncing");
            if (choice != DialogChoice.Primary) return;
            await Task.Run(() => DispatchRevisionService.ApplyResourceRevision(path, live.ResRevision, live.SilenceRevision, live.DataRevision, live.AudioRevision));
            App.Logger.Info($"Synced hotfix revision {live.ResRevision}.");
        }
        int synced = await Task.Run(() => SlimmerEngine.SyncManifests(path));
        App.Logger.Info($"Protected {synced} removed files." + (live.Success ? "" : " The live revision was unavailable, so a hotfix could not be ruled out."));
    }

    private async void BtnChoose_Click(object? sender, RoutedEventArgs e) => await App.MainWin!.ChooseFolderAsync();
    private void BtnSpace_Click(object? sender, RoutedEventArgs e) => App.MainWin?.ShowPage(1);
}
