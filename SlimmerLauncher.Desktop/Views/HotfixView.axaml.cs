using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher.Views;

public partial class HotfixView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };

    private const string Good = "#7CE8B8";

    public HotfixView() => InitializeComponent();

    public void BindInstall(GameInstallStatus install)
    {
        if (install.GamePath != _install.GamePath)
        {
            LblServer.Text = "Not checked";
            LblResult.IsVisible = false;
            TxtManualR.Text = "";
        }
        _install = install;
        LblLocal.Text = install.IsValid && install.LocalResRevision != "?" ? install.LocalResRevision : "Unknown";
        LblFull.Text = install.IsValid ? $"Full version: {install.FullVersionString}" : "Choose the game folder first.";
        SetBusy(false);
    }

    private void SetBusy(bool busy) =>
        BtnSync.IsEnabled = BtnCheck.IsEnabled = BtnManual.IsEnabled = BtnClean.IsEnabled = !busy && _install.IsValid;

    private void ShowResult(string text, string colour)
    {
        LblResult.IsVisible = true;
        LblResult.Text = text;
        LblResult.Foreground = Link.Fill = LinkIcon.Foreground = Brush.Parse(colour);
        LinkIcon.Data = Geometry.Parse(colour == Good ? "M9.5,19 L3,12.5 L5,10.5 L9.5,15 L19,5.5 L21,7.5 Z" : "M11,3 H13 V14 H11 Z M11,17 H13 V20 H11 Z");
    }

    private async Task<LiveRevisionResult> QueryAsync()
    {
        ShowResult("Asking the game server...", "#E6DFF0");
        string? seed = string.IsNullOrWhiteSpace(TxtSeed.Text) ? null : TxtSeed.Text.Trim();
        string path = _install.GamePath;
        var live = await Task.Run(() => DispatchRevisionService.FetchLiveRevisionsAsync(path, seed));
        if (live.Success)
        {
            LblServer.Text = live.ResRevision;
            bool same = _install.LocalResRevision == live.ResRevision && _install.LocalResRevisionEternal == live.ResRevision;
            ShowResult(same ? "Up to date. Nothing to sync." : "A hotfix is out. Sync before you play.", same ? Good : "#FFD479");
            App.Logger.Info($"Server revision {live.ResRevision} ({live.Source}).");
        }
        else
        {
            LblServer.Text = "Unavailable";
            ShowResult("The server can't be asked about this game version yet, and no newer hotfix was found on this computer. You can play. If a large download starts at the login door, stop it, close the game, then use Check and sync.", "#FFD479");
            App.Logger.Info("Hotfix check: the server doesn't answer for this game version yet.");
        }
        return live;
    }

    private async void BtnCheck_Click(object? sender, RoutedEventArgs e)
    {
        SetBusy(true);
        try { await QueryAsync(); }
        catch (Exception ex)
        {
            ShowResult($"Couldn't check: {ex.Message}", "#FF7590");
            App.Logger.Info($"Revision check error: {ex}");
        }
        finally { SetBusy(false); }
    }

    private async Task RunAsync(string name, Func<string, Task> action)
    {
        if (!_install.IsValid) return;
        if (App.MainWin?.PlayPage.IsUpdating == true)
        {
            await Dialog.ShowAsync(this, "An update is running", "Wait for it to finish first.");
            return;
        }
        SetBusy(true);
        string path = _install.GamePath;
        await GameGuard.RunAsync(this, path, name, () => action(path));
        SetBusy(false);
    }

    private async void BtnSync_Click(object? sender, RoutedEventArgs e) => await RunAsync("sync the hotfix", async path =>
    {
        var live = await QueryAsync();
        if (live.Success) await ApplyAsync(path, live.ResRevision, live.SilenceRevision, live.DataRevision, live.AudioRevision);
    });

    private async void BtnManual_Click(object? sender, RoutedEventArgs e) => await RunAsync("apply the revision", async path =>
    {
        string r = (TxtManualR.Text ?? "").Trim().TrimStart('R', 'r');
        await ApplyAsync(path, r, null, null, r);
    });

    private async Task ApplyAsync(string path, string r, string? s, string? d, string? a)
    {
        int synced = await Task.Run(() =>
        {
            DispatchRevisionService.ApplyResourceRevision(path, r, s, d, a);
            return SlimmerEngine.SyncManifests(path);
        });
        ShowResult($"Synced to {r}. {synced} removed files are protected.", Good);
        App.Logger.Info(LblResult.Text!);
        App.MainWin?.RefreshAll();
    }

    private async void BtnClean_Click(object? sender, RoutedEventArgs e) => await RunAsync("clear downloads", async path =>
    {
        await Task.Run(() => SlimmerEngine.PurgeDownloadArtifacts(path));
        ShowResult("Unfinished downloads cleared.", Good);
        App.Logger.Info("Cleared unfinished in-game downloads.");
    });
}
