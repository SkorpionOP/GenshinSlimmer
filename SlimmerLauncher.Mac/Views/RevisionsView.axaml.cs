using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher.Views;

public partial class RevisionsView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };

    public RevisionsView() => InitializeComponent();

    public void BindInstall(GameInstallStatus install)
    {
        _install = install;
        SetBusy(false);
        LblVersionString.Text = install.IsValid ? install.FullVersionString : "No valid game install detected";
        LblLocalR.Text = install.IsValid ? install.LocalResRevision : "--";
        LblLocalEternal.Text = install.IsValid ? install.LocalResRevisionEternal : "--";
        LblLocalS.Text = install.IsValid ? install.LocalSilenceRevision : "--";
        LblLocalD.Text = install.IsValid ? install.LocalDataRevision : "--";
        if (install.IsValid && string.IsNullOrWhiteSpace(TxtManualR.Text) && install.LocalResRevision != "?")
            TxtManualR.Text = install.LocalResRevision;
    }

    private void SetBusy(bool busy) =>
        BtnQueryServer.IsEnabled = BtnAutoFetchSync.IsEnabled = BtnManualApply.IsEnabled = BtnCleanTmp.IsEnabled = !busy && _install.IsValid;

    private async Task<LiveRevisionResult> QueryAsync()
    {
        LblServerSource.Text = "Querying live dispatch server...";
        var seed = string.IsNullOrWhiteSpace(TxtCustomSeed.Text) ? null : TxtCustomSeed.Text.Trim();
        var path = _install.GamePath;
        var live = await Task.Run(() => DispatchRevisionService.FetchLiveRevisionsAsync(path, seed));
        if (live.Success)
        {
            bool match = _install.LocalResRevision == live.ResRevision && _install.LocalResRevisionEternal == live.ResRevision;
            LblServerSource.Text = $"{live.Source} — {(match ? "UP TO DATE" : "NEW SILENT UPDATE DETECTED")}";
            LblServerSource.Foreground = Brush.Parse(match ? "#3FB950" : "#E3B341");
            LblServerNumbers.Text = $"Server R: {live.ResRevision}  |  Server S: {live.SilenceRevision}  |  Server D: {live.DataRevision}";
            TxtManualR.Text = live.ResRevision;
            App.Logger.Info($"{live.Source}: R={live.ResRevision}, S={live.SilenceRevision}, D={live.DataRevision}");
        }
        else
        {
            LblServerSource.Text = live.ErrorMessage;
            LblServerSource.Foreground = Brush.Parse("#FF7B72");
            LblServerNumbers.Text = $"Local R: {_install.LocalResRevision}  |  Live R: unavailable";
            App.Logger.Info($"Live dispatch failed: {live.ErrorMessage}");
        }
        return live;
    }

    private async void BtnQueryServer_Click(object? sender, RoutedEventArgs e)
    {
        SetBusy(true);
        try { await QueryAsync(); }
        catch (Exception ex)
        {
            LblServerSource.Text = $"Query failed: {ex.Message}";
            App.Logger.Info($"Live dispatch query error: {ex}");
        }
        finally { SetBusy(false); }
    }

    private async Task RunAsync(string name, Func<string, Task> action)
    {
        if (!_install.IsValid) return;
        if (App.MainWin?.LauncherPage.IsUpdating == true)
        {
            await Dialog.ShowAsync(this, "Update In Progress", "Wait for the update to finish first.");
            return;
        }
        SetBusy(true);
        string path = _install.GamePath;
        await GameGuard.RunAsync(this, path, name, () => action(path));
        SetBusy(false);
    }

    private async void BtnAutoFetchSync_Click(object? sender, RoutedEventArgs e) => await RunAsync("Auto-Fetch & Sync", async path =>
    {
        var live = await QueryAsync();
        if (!live.Success)
        {
            await Dialog.ShowAsync(this, "Auto-Fetch Failed", live.ErrorMessage);
            return;
        }
        await ApplyAsync(path, live.ResRevision, live.SilenceRevision, live.DataRevision, live.AudioRevision);
    });

    private async void BtnManualApply_Click(object? sender, RoutedEventArgs e) => await RunAsync("Apply Revision", async path =>
    {
        string r = (TxtManualR.Text ?? "").Trim().TrimStart('R', 'r');
        await ApplyAsync(path, r, null, null, r);
    });

    private static async Task ApplyAsync(string path, string r, string? s, string? d, string? a)
    {
        int synced = await Task.Run(() =>
        {
            DispatchRevisionService.ApplyResourceRevision(path, r, s, d, a);
            return SlimmerEngine.SyncManifests(path);
        });
        App.Logger.Info($"Applied R{r} (+ res_revision_eternal), cleaned stuck downloads, synced {synced} manifest entries.");
        App.MainWin?.RefreshAllViews();
    }

    private async void BtnCleanTmp_Click(object? sender, RoutedEventArgs e) => await RunAsync("Cleanup", async path =>
    {
        await Task.Run(() => SlimmerEngine.PurgeDownloadArtifacts(path));
        App.Logger.Info("Cleaned stuck .tmp and *versions_remote* downloads.");
    });
}
