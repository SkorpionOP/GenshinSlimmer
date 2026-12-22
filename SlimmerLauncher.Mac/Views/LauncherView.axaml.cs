using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher.Views;

public partial class LauncherView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };
    private SophonBranchDescriptor? _mainBranch;
    private SophonBranchDescriptor? _preBranch;
    private UpdatePlan? _currentPlan;
    private CancellationTokenSource? _updateCts;
    private bool _gameRunning;
    private bool _polling;

    public bool IsUpdating => _updateCts != null;

    public LauncherView()
    {
        InitializeComponent();
        var (_, gender, skipUgc) = GameLocatorService.LoadSavedSettings();
        CmbGenderMode.SelectedIndex = (int)gender;
        ChkSkipMissingUgc.IsChecked = skipUgc;
        CmbGenderMode.SelectionChanged += (_, _) => OnOptionChanged();
        ChkSkipMissingUgc.IsCheckedChanged += (_, _) => OnOptionChanged();

        var poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        poll.Tick += (_, _) => _ = PollGameAsync();
        AttachedToVisualTree += (_, _) => poll.Start();
        DetachedFromVisualTree += (_, _) => poll.Stop();
    }

    public async void BindInstall(GameInstallStatus install)
    {
        _install = install;
        _currentPlan = null;
        RefreshButtons();
        if (!install.IsValid)
        {
            LblInstallSummary.Text = "Game not found. Install it with Yaagl first, or use Browse... to select the folder that contains GenshinImpact.exe.";
            LblInstalledVer.Text = "Installed: --";
            LblAudioPacks.Text = "Audio: --";
            LblServerVer.Text = "Latest Server: --";
            return;
        }

        LblInstalledVer.Text = $"Installed: {install.GameVersion}";
        LblAudioPacks.Text = $"Audio: {string.Join(", ", install.InstalledAudioLangs)}";
        LblInstallSummary.Text = YaaglService.DataDirFor(install.GamePath) is { } dir
            ? $"Game folder managed by {Path.GetFileName(dir)}."
            : "This folder is not the one selected in Yaagl. Slimming works, but Yaagl won't launch this copy.";

        try
        {
            (_mainBranch, _preBranch) = await SophonUpdaterService.FetchGameBranchesAsync();
            LblServerVer.Text = _install.GameVersion != _mainBranch.Tag ? $"Update Available: {_mainBranch.Tag}"
                : _preBranch != null ? $"Latest: {_mainBranch.Tag} (Pre-Download: {_preBranch.Tag} Ready!)"
                : $"Latest Server: {_mainBranch.Tag} (Up to Date)";
            App.Logger.Info($"Server check: Installed={_install.GameVersion}, Latest={_mainBranch.Tag}" + (_preBranch != null ? $", PreDownload={_preBranch.Tag}" : ""));
        }
        catch (Exception ex)
        {
            LblServerVer.Text = "Server check offline";
            App.Logger.Info($"Failed to query game branches: {ex.Message}");
        }
    }

    private void OnOptionChanged()
    {
        if (!_install.IsValid) return;
        GameLocatorService.SaveSettings(_install.GamePath, (GenderSkipMode)CmbGenderMode.SelectedIndex, ChkSkipMissingUgc.IsChecked == true);
        if (_currentPlan != null && !IsUpdating) _ = CheckForUpdateAsync(); // the plan depends on these options
    }

    private void BtnCheckUpdate_Click(object? sender, RoutedEventArgs e) => _ = CheckForUpdateAsync();

    private async Task CheckForUpdateAsync()
    {
        if (!_install.IsValid) return;
        BtnCheckUpdate.IsEnabled = false;
        BtnStartUpdate.IsEnabled = false;
        CmbGenderMode.IsEnabled = ChkSkipMissingUgc.IsEnabled = false;
        _currentPlan = null;
        LblProgressStatus.Text = "Reading update manifests...";

        try
        {
            (_mainBranch, _preBranch) = await SophonUpdaterService.FetchGameBranchesAsync();
            var branch = _install.GameVersion == _mainBranch.Tag && _preBranch != null ? _preBranch : _mainBranch;
            var plan = await SophonUpdaterService.BuildUpdatePlanAsync(
                _install, branch, (GenderSkipMode)CmbGenderMode.SelectedIndex, ChkSkipMissingUgc.IsChecked == true);
            _currentPlan = plan;

            LblPlanDownload.Text = SlimmerEngine.FormatBytes(plan.TotalDownloadBytes);
            LblPlanStubsSaved.Text = SlimmerEngine.FormatBytes(plan.SavedStubBytes);
            LblPlanStubsCount.Text = $"{plan.SkippedExistingStubsCount} stubs/UGC skipped";
            LblPlanGenderSaved.Text = SlimmerEngine.FormatBytes(plan.SavedGenderBytes);
            LblPlanGenderCount.Text = $"{plan.SkippedGenderCutscenesCount} opposite-gender skipped";
            LblPlanUnused.Text = $"{plan.UnusedFilesToDelete.Count} files";

            if (!plan.UpdateAvailable)
            {
                LblPlanFiles.Text = $"Already on {plan.TargetVersion}";
                LblProgressStatus.Text = $"Game is up to date ({plan.CurrentVersion}).";
                return;
            }

            LblPlanFiles.Text = $"{plan.PatchCount} HDiffs + {plan.NewFileCount} new ({plan.AlreadyUpToDateCount} verified)";
            LblPlanMode.Text = plan.IsPreDownload ? $"Pre-Download ({plan.TargetVersion})"
                : plan.SupportsDeltaPatch ? "Fast HDiff Delta" : "Chunked Update (Skip Stubs)";
            BtnStartUpdate.Content = plan.IsPreDownload ? $"Pre-Download {plan.TargetVersion}" : $"Update {plan.CurrentVersion} → {plan.TargetVersion}";
            LblProgressStatus.Text = $"Ready: {plan.CurrentVersion} → {plan.TargetVersion}. Download {SlimmerEngine.FormatBytes(plan.TotalDownloadBytes)}, skipping {SlimmerEngine.FormatBytes(plan.SavedStubBytes + plan.SavedGenderBytes)}.";
            App.Logger.Info(LblProgressStatus.Text);
        }
        catch (Exception ex)
        {
            LblProgressStatus.Text = $"Update check failed: {ex.Message}";
            App.Logger.Info($"Update check error: {ex}");
        }
        finally
        {
            RefreshButtons();
        }
    }

    private async void BtnStartUpdate_Click(object? sender, RoutedEventArgs e)
    {
        if (!_install.IsValid || IsUpdating || _currentPlan is not { UpdateAvailable: true } plan) return;
        BtnStartUpdate.IsEnabled = false;
        await GameGuard.RunAsync(this, _install.GamePath, "Update", () => RunUpdateAsync(plan), yaaglMustBeClosed: true);
        RefreshButtons();
    }

    private async Task RunUpdateAsync(UpdatePlan plan)
    {
        _updateCts = new CancellationTokenSource();
        RefreshButtons();
        BtnCancelUpdate.IsEnabled = true;
        bool done = false;
        try
        {
            using var awake = GameGuard.PreventSleep();
            App.Logger.Info($"Starting update {plan.CurrentVersion} -> {plan.TargetVersion}...");
            await SophonUpdaterService.ExecuteUpdatePlanAsync(_install, plan, new Progress<UpdateProgressReport>(ShowProgress), App.Logger.Info, _updateCts.Token);
            done = true;
        }
        catch (OperationCanceledException)
        {
            LblProgressStatus.Text = "Update cancelled. Verified files stay staged for resume.";
            App.Logger.Info("Update cancelled by user.");
        }
        catch (Exception ex)
        {
            LblProgressStatus.Text = $"Update error: {ex.Message}";
            throw;
        }
        finally
        {
            _updateCts.Dispose();
            _updateCts = null;
            BtnCancelUpdate.IsEnabled = false;
            RefreshButtons();
        }

        if (!done) return;
        ProgUpdate.Value = 100;
        LblProgressSpeed.Text = "";
        LblProgressStatus.Text = plan.IsPreDownload ? $"Pre-Download {plan.TargetVersion} complete!" : $"Updated to {plan.TargetVersion}. Manifests & stubs are synced.";
        App.MainWin?.RefreshAllViews();
        await Dialog.ShowAsync(this, plan.IsPreDownload ? "Pre-Download Complete" : "Update Complete", plan.IsPreDownload
            ? "The files are staged. Come back here on release day to apply them."
            : "Open Yaagl and press Play.\n\nIf a hotfix starts downloading at the login door, close the game and run Auto-Fetch R & Full Sync in Revisions & Hotfixes.");
    }

    private void ShowProgress(UpdateProgressReport r)
    {
        if (!IsUpdating) return; // late report after completion or cancel
        ProgUpdate.Value = r.TotalBytesToDownload > 0 ? Math.Clamp(100.0 * r.BytesDownloaded / r.TotalBytesToDownload, 0, 100) : 0;
        LblProgressStatus.Text = $"{r.Stage} ({r.CompletedItems}/{r.TotalItems}): {Path.GetFileName(r.CurrentFile)}";
        string speed = r.SpeedBytesPerSec > 0 ? $"  {r.SpeedBytesPerSec / (1024.0 * 1024.0):F1} MB/s" : "";
        string eta = "";
        if (r.SpeedBytesPerSec > 1024 * 50 && r.TotalBytesToDownload > r.BytesDownloaded)
        {
            var rem = TimeSpan.FromSeconds((r.TotalBytesToDownload - r.BytesDownloaded) / r.SpeedBytesPerSec);
            eta = rem.TotalHours >= 1 ? $"  |  ETA {(int)rem.TotalHours}h {rem.Minutes:D2}m" : $"  |  ETA {rem.Minutes:D2}:{rem.Seconds:D2}";
        }
        LblProgressSpeed.Text = $"{SlimmerEngine.FormatBytes(r.BytesDownloaded)} / {SlimmerEngine.FormatBytes(r.TotalBytesToDownload)}{speed}{eta}";
    }

    private void BtnCancelUpdate_Click(object? sender, RoutedEventArgs e)
    {
        _updateCts?.Cancel();
        BtnCancelUpdate.IsEnabled = false;
    }

    private async Task PollGameAsync()
    {
        if (_polling) return;
        _polling = true;
        try
        {
            bool running = await YaaglService.IsGameRunningAsync();
            if (running != _gameRunning)
            {
                _gameRunning = running;
                RefreshButtons();
            }
        }
        catch { }
        finally { _polling = false; }
    }

    private void RefreshButtons()
    {
        BtnLaunchGame.IsEnabled = _install.IsValid && !IsUpdating && !_gameRunning;
        BtnLaunchGame.Content = IsUpdating ? "Updating..." : _gameRunning ? "Game Running" : "Play in Yaagl";
        BtnOpenFolder.IsEnabled = _install.IsValid;
        BtnCheckUpdate.IsEnabled = _install.IsValid && !IsUpdating;
        BtnStartUpdate.IsEnabled = _install.IsValid && !IsUpdating && _currentPlan is { UpdateAvailable: true };
        CmbGenderMode.IsEnabled = ChkSkipMissingUgc.IsEnabled = !IsUpdating;
    }

    // Yaagl applies its Wine/DXMT patches around each launch, so the game has to be started from there.
    private async void BtnLaunchGame_Click(object? sender, RoutedEventArgs e)
    {
        BtnLaunchGame.IsEnabled = false;
        await GameGuard.RunAsync(this, _install.GamePath, "Launch", async () =>
        {
            await ProtectStubsAsync(_install.GamePath);
            if (await YaaglService.OpenAppAsync(_install.GamePath)) App.Logger.Info("Opened Yaagl.");
            else await Dialog.ShowAsync(this, "Yaagl Not Found", "macOS could not open Yaagl. Make sure \"Yaagl OS\" is in your Applications folder.");
        }, allowPendingPatch: true);
        RefreshButtons();
    }

    /// <summary>
    /// Keeps the game from re-downloading stubbed files at the login door: re-registers every stub in the game's manifests
    /// and offers to sync a silent hotfix revision. Does nothing on an install that has no stubs.
    /// </summary>
    private async Task ProtectStubsAsync(string path)
    {
        if (!await Task.Run(() => SlimmerEngine.GetStubbedFileMap(path).FileNames.Count > 0)) return;

        LblProgressStatus.Text = "Protecting stubs: checking for a silent hotfix...";
        // Must run before SyncManifests, which clears the cache_versions_* files this can recover a revision from.
        var live = await Task.Run(() => DispatchRevisionService.FetchLiveRevisionsAsync(path));
        var local = GameLocatorService.InspectInstall(path);
        if (live.Success && (live.ResRevision != local.LocalResRevision || live.ResRevision != local.LocalResRevisionEternal))
        {
            var choice = await Dialog.ShowAsync(this, "Hotfix Detected",
                $"The server is on R{live.ResRevision}, this install is on R{local.LocalResRevision}. Sync now so the game doesn't re-download stubbed files at the login door?",
                "Sync & Continue", cancel: "Skip");
            if (choice != DialogChoice.Primary)
            {
                LblProgressStatus.Text = "Hotfix sync skipped.";
                return;
            }
            await Task.Run(() => DispatchRevisionService.ApplyResourceRevision(path, live.ResRevision, live.SilenceRevision, live.DataRevision, live.AudioRevision));
            App.Logger.Info($"Applied R{live.ResRevision} before launch.");
        }

        int synced = await Task.Run(() => SlimmerEngine.SyncManifests(path));
        LblProgressStatus.Text = $"Stubs protected: {synced} manifest entries synced.";
        App.Logger.Info(LblProgressStatus.Text + (live.Success ? "" : " Live revision was unavailable, so a silent hotfix could not be ruled out."));
        App.MainWin?.RefreshAllViews();
    }

    private void BtnOpenFolder_Click(object? sender, RoutedEventArgs e) => GameGuard.Open(_install.GamePath);
}
