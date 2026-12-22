using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using SlimmerLauncher.Models;

namespace SlimmerLauncher.Views;

public partial class WishView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };
    private WishDatabase _db = new();
    private IReadOnlyList<BannerStats> _stats = [];
    private CancellationTokenSource? _syncCts;

    public WishView()
    {
        InitializeComponent();
        BannerTabs.SelectedIndex = 0;
        BannerTabs.SelectionChanged += (_, _) => UpdateSelectedBannerDetails();
        _db = WishTrackerService.Load();
        RefreshUI();
    }

    public void BindInstall(GameInstallStatus install)
    {
        _install = install;
        BtnSync.IsEnabled = _syncCts == null;
    }

    private void RefreshUI()
    {
        _stats = WishTrackerService.ComputeAllStats(_db);
        CardChar.Content = _stats.ElementAtOrDefault(0);
        CardWeapon.Content = _stats.ElementAtOrDefault(1);
        CardStandard.Content = _stats.ElementAtOrDefault(2);
        CardChronicled.Content = _stats.ElementAtOrDefault(3);
        CardBeginner.Content = _stats.ElementAtOrDefault(4);
        MonthlyChart.Points = WishTrackerService.ComputeMonthlySeries(_db);
        bool empty = _db.Items.Count == 0;
        EmptyState.IsVisible = empty;

        int total = _db.Items.Count;
        LblSubtitle.Text = empty
            ? "Live pity tracking & pull history saved locally — works on both Windows and macOS (Yaagl)."
            : $"{total:N0} pulls saved locally ({total * 160L:N0} Primogems) • last synced {_db.LastSynced:MMM d, yyyy 'at' HH:mm}";

        UpdateSelectedBannerDetails();
        // Lazy-load 5★ character & weapon portrait icons from the Genshin Wiki API (cached locally).
        var allFiveStars = _stats.SelectMany(s => s.FiveStars).ToList();
        if (allFiveStars.Count > 0) _ = WishIconService.LoadIconsAsync(allFiveStars);
    }

    private void UpdateSelectedBannerDetails()
    {
        int idx = Math.Clamp(BannerTabs.SelectedIndex, 0, Math.Max(_stats.Count - 1, 0));
        if (_stats.Count == 0) return;
        var b = _stats[idx];
        LblFiveRate.Text = $"{b.FiveStarCount} ({b.FiveRateText})";
        LblFiveAvg.Text = b.FiveAvgText;
        LblFourRate.Text = $"{b.FourStarCount} ({b.FourRateText})";
        LblFourSplit.Text = $"{b.FourStarCharacters} / {b.FourStarWeapons}";
        FiveStarList.ItemsSource = b.FiveStars;
        LblNoFiveStars.IsVisible = b.FiveStars.Count == 0;
    }

    private void ShowStatus(string text, string bg, string border, string dot)
    {
        StatusBanner.IsVisible = true;
        StatusBanner.Background = Brush.Parse(bg);
        StatusBanner.BorderBrush = Brush.Parse(border);
        StatusDot.Fill = Brush.Parse(dot);
        LblStatus.Text = text;
    }

    private async void BtnSync_Click(object? sender, RoutedEventArgs e)
    {
        if (!_install.IsValid)
        {
            ShowStatus("Choose your game folder first, or use More → Sync from pasted URL.", "#33FFD479", "#66FFD479", "#FFD479");
            return;
        }
        ShowStatus("Reading your local game web cache...", "#33FFD479", "#66FFD479", "#FFD479");
        var urlResult = await Task.Run(() => WishHistoryService.ExtractUrl(_install.GamePath));
        if (!urlResult.Success || string.IsNullOrWhiteSpace(urlResult.Url))
        {
            ShowStatus(urlResult.Message, "#33FFD479", "#66FFD479", "#FFD479");
            return;
        }
        await RunSyncAsync(urlResult.Url);
    }

    private async void BtnSyncPaste_Click(object? sender, RoutedEventArgs e)
    {
        string url = (TxtPasteUrl.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            ShowStatus("Paste a wish history URL first.", "#33FFD479", "#66FFD479", "#FFD479");
            return;
        }
        PastePanel.IsVisible = false;
        await RunSyncAsync(url);
    }

    private async Task RunSyncAsync(string url)
    {
        if (_syncCts != null) return;
        _syncCts = new CancellationTokenSource();
        BtnSync.IsVisible = false;
        BtnCancel.IsVisible = true;
        try
        {
            var progress = new Progress<string>(msg => ShowStatus(msg, "#33FFD479", "#66FFD479", "#FFD479"));
            var (db, added, error) = await WishTrackerService.SyncAsync(url, _db, progress, _syncCts.Token);
            _db = db;
            RefreshUI();

            if (error != null)
            {
                ShowStatus(error, "#38FF5A7A", "#66FF8FA6", "#FF7590");
                App.Logger.Info($"Wish sync failed: {error}");
            }
            else
            {
                string msg = added == 0
                    ? "Already up to date — no new pulls found."
                    : $"Synced {added:N0} new {(added == 1 ? "pull" : "pulls")}! Total saved: {_db.Items.Count:N0}.";
                ShowStatus(msg, "#337CE8B8", "#667CE8B8", "#7CE8B8");
                App.Logger.Info($"Wish sync: {msg}");
            }
        }
        catch (OperationCanceledException)
        {
            ShowStatus("Sync cancelled. Any previously saved pulls are kept.", "#33FFD479", "#66FFD479", "#FFD479");
        }
        catch (Exception ex)
        {
            ShowStatus($"Couldn't reach HoYoverse: {ex.Message}", "#38FF5A7A", "#66FF8FA6", "#FF7590");
            App.Logger.Info($"Wish sync error: {ex}");
        }
        finally
        {
            _syncCts.Dispose();
            _syncCts = null;
            BtnSync.IsVisible = true;
            BtnCancel.IsVisible = false;
        }
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e) => _syncCts?.Cancel();

    private async void MenuCopyUrl_Click(object? sender, RoutedEventArgs e)
    {
        if (!_install.IsValid)
        {
            ShowStatus("Choose your game folder first.", "#33FFD479", "#66FFD479", "#FFD479");
            return;
        }
        var res = await Task.Run(() => WishHistoryService.ExtractUrl(_install.GamePath));
        if (res.Success && res.Url != null && TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
        {
            await cb.SetTextAsync(res.Url);
            ShowStatus("Copied your wish URL to the clipboard for paimon.moe!", "#337CE8B8", "#667CE8B8", "#7CE8B8");
        }
        else
        {
            ShowStatus(res.Message, "#33FFD479", "#66FFD479", "#FFD479");
        }
    }

    private void MenuOpenPaimon_Click(object? sender, RoutedEventArgs e) => GameGuard.Open("https://paimon.moe/wish/import");
    private void MenuPasteToggle_Click(object? sender, RoutedEventArgs e) => PastePanel.IsVisible = true;
    private void BtnClosePaste_Click(object? sender, RoutedEventArgs e) => PastePanel.IsVisible = false;

    private async void MenuClear_Click(object? sender, RoutedEventArgs e)
    {
        if (await Dialog.ShowAsync(this, "Clear saved wish history?",
                "Removes your local wish history cache (wishes.json). Your game files are not touched.",
                "Clear", cancel: "Cancel") != DialogChoice.Primary) return;
        _db = new WishDatabase();
        WishTrackerService.Save(_db);
        RefreshUI();
        ShowStatus("Cleared local wish history.", "#33FFD479", "#66FFD479", "#FFD479");
    }
}
