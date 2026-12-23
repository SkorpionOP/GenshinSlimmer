using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SlimmerLauncher.Models;

namespace SlimmerLauncher.Views;

public partial class WishView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };
    private WishDatabase _db = new();
    private string _uid = "";
    private IReadOnlyList<BannerStats> _stats = [];
    private IReadOnlyList<CollectionEntry> _collection = [];
    private CancellationTokenSource? _syncCts;
    private DateTime? _cacheTried;
    private bool _readable = true, _filling;

    public WishView()
    {
        InitializeComponent();
        Tabs.SelectionChanged += (_, _) => ShowTab();
        BannerList.SelectionChanged += (_, _) => ShowBanner();
        CmbAccount.SelectionChanged += (_, _) => { if (!_filling && CmbAccount.SelectedItem is AccountChoice a) { _uid = a.Uid; Refresh(); } };
        foreach (var box in new Control[] { RankFilter, BannerFilter, TypeFilter })
            ((Avalonia.Controls.Primitives.SelectingItemsControl)box).SelectionChanged += (_, _) => ShowHistory();
        TxtSearch.TextChanged += (_, _) => ShowHistory();
        CollectionFilter.SelectionChanged += (_, _) => ShowCollection();
        PlanBanner.SelectionChanged += (_, _) => FillPlan();
        foreach (var n in new[] { NumPrimos, NumFates, NumPity, NumCopies, NumDays }) n.ValueChanged += (_, _) => ShowPlan();
        ChkWelkin.IsCheckedChanged += (_, _) => ShowPlan();
        ChkGuaranteed.IsCheckedChanged += (_, _) => ShowPlan();
        MenuAuto.IsChecked = CompanionState.Current.AutoSync;

        try
        {
            _db = WishTrackerService.Load(out var problem);
            if (problem != null) ShowStatus(problem, Mood.Bad);
        }
        catch (Exception ex)
        {
            // Saving now would replace a history we merely failed to open.
            _readable = false;
            ShowStatus($"Your saved history could not be opened: {ex.Message} Restart the app to try again.", Mood.Bad);
        }
        _uid = WishAnalysis.Accounts(_db).FirstOrDefault() ?? "";
        Refresh();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        timer.Tick += (_, _) => _ = AutoSyncAsync();
        AttachedToVisualTree += (_, _) => timer.Start();
        DetachedFromVisualTree += (_, _) => timer.Stop();
    }

    private sealed record AccountChoice(string Uid, int Pulls)
    {
        public override string ToString() => Uid.Length == 0 ? "Unlabelled pulls" : $"UID {Uid}";
    }

    public string Uid => _uid;
    public void RedrawChart() => MonthlyChart.InvalidateVisual();

    public void BindInstall(GameInstallStatus install)
    {
        _install = install;
        _ = AutoSyncAsync();
    }

    // --- Showing ---

    /// <summary>Recalculates everything shown. Also needed after a theme change, because rarity colours differ.</summary>
    public void Refresh()
    {
        var accounts = _db.Items.CountBy(_uid);
        _filling = true;
        CmbAccount.ItemsSource = accounts.Select(a => new AccountChoice(a.Uid, a.Pulls)).ToList();
        CmbAccount.SelectedIndex = accounts.FindIndex(a => a.Uid == _uid);
        CmbAccount.IsVisible = accounts.Count > 1;
        _filling = false;

        var items = _db.Items.Where(i => i.Uid == _uid).ToList();
        _stats = WishAnalysis.Analyze(items);
        _collection = WishAnalysis.Collection(items);
        MonthlyChart.Points = WishAnalysis.Monthly(items);

        LblSubtitle.Text = items.Count == 0 ? "Pity, 50/50 results and every pull, kept on this device."
            : $"{items.Count:N0} pulls since {items.Min(i => i.Time)![..10]}. Last synced {(_db.LastSynced is { } t ? t.ToString("d MMM yyyy, HH:mm") : "never")}.";
        foreach (var m in new[] { MenuExport, MenuCsv, MenuClear }) m.IsEnabled = _db.Items.Count > 0;
        BtnSync.IsEnabled = MenuFull.IsEnabled = _readable;

        int banner = Math.Max(BannerList.SelectedIndex, 0);
        var used = _stats.Where(s => s.Pulls.Count > 0 || s.Definition.Code is "301" or "302" or "200").ToList();
        BannerList.ItemsSource = used;
        BannerList.SelectedIndex = Math.Min(banner, used.Count - 1);

        int filter = Math.Max(BannerFilter.SelectedIndex, 0);
        BannerFilter.ItemsSource = used.Select(s => s.Name).Prepend("All banners").ToList();
        BannerFilter.SelectedIndex = Math.Min(filter, used.Count);

        ShowTab();
        ShowHistory();
        ShowCollection();
        FillPlan();
        _ = WishIconService.LoadAsync(_stats.SelectMany(s => s.Pulls).OrderByDescending(p => p.Rank).Select(p => p.Icon));
    }

    private void ShowTab()
    {
        bool empty = _db.Items.Count == 0;
        int tab = Tabs.SelectedIndex;
        OverviewTab.IsVisible = tab == 0 && !empty;
        HistoryTab.IsVisible = tab == 1 && !empty;
        CollectionTab.IsVisible = tab == 2 && !empty;
        PlannerTab.IsVisible = tab == 3; // works without history
        EmptyState.IsVisible = empty && tab != 3;
    }

    private void ShowBanner()
    {
        if (BannerList.SelectedItem is not BannerStats b) return;
        LblFiveTitle.Text = $"5★ from {b.Name}";
        LblStatsTitle.Text = b.Name;
        FiveColumns.ItemsSource = b.Fives;
        LblNoFives.IsVisible = b.Fives.Count == 0;
        Dispatcher.UIThread.Post(() => FiveScroll.ScrollToEnd(), DispatcherPriority.Background); // newest on the right
        FourList.ItemsSource = b.Fours.Reverse().Take(16).ToList();

        int n = b.Pulls.Count;
        var lines = new List<StatLine>
        {
            new("Primogems worth", $"{n * 160L:N0}"),
            new("5★", n == 0 ? "0" : $"{b.Fives.Count} ({100.0 * b.Fives.Count / n:F2}%)"),
            new("Average 5★ pity", b.AverageFive is { } a ? $"{a:F1}" : "Not enough data", $"Players average about {b.Definition.AveragePity:F0}. Lower is luckier. A first 5★ whose count began before your log is left out."),
        };
        if (b.AverageFive is { } mine)
        {
            double diff = b.Definition.AveragePity - mine;
            lines.Add(new("Compared to average", Math.Abs(diff) < 0.5 ? "About the same" : $"{Math.Abs(diff):F0} pulls {(diff > 0 ? "earlier" : "later")}"));
        }
        if (b.Definition.HasFeatured)
            lines.Add(new(b.Definition.Code == "302" ? "75/25 won" : "50/50 won", b.Won + b.Lost == 0 ? "None yet" : $"{b.Won} of {b.Won + b.Lost}", "Guaranteed 5★ don't count."));
        lines.Add(new("4★", n == 0 ? "0" : $"{b.Fours.Count} ({100.0 * b.Fours.Count / n:F2}%)"));
        lines.Add(new("4★ characters / weapons", $"{b.Fours.Count(IsCharacter)} / {b.Fours.Count(p => !IsCharacter(p))}"));
        lines.Add(new("4★ pity", $"{b.FourPity} / 10"));
        StatList.ItemsSource = lines;
    }

    private static bool IsCharacter(PullRow p) => p.Item.ItemType.Equals("Character", StringComparison.OrdinalIgnoreCase);

    private void ShowHistory()
    {
        string search = (TxtSearch.Text ?? "").Trim();
        var banner = BannerFilter.SelectedIndex > 0 ? BannerFilter.SelectedItem as string : null;
        int rank = RankFilter.SelectedIndex, type = TypeFilter.SelectedIndex;
        var rows = _stats.Where(s => banner == null || s.Name == banner).SelectMany(s => s.Pulls)
            .Where(p => rank switch { 0 => p.Rank >= 4, 1 => p.Rank == 5, 2 => p.Rank == 4, _ => true })
            .Where(p => type <= 0 || IsCharacter(p) == (type == 1))
            .Where(p => search.Length == 0 || p.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Item.Time, StringComparer.Ordinal).ThenByDescending(p => p.Number).ToList();
        HistoryList.ItemsSource = rows;
        LblNoRows.IsVisible = rows.Count == 0;
        LblCount.Text = $"{rows.Count:N0} {(rows.Count == 1 ? "pull" : "pulls")}";
    }

    private void ShowCollection()
    {
        var shown = _collection.Where(e => e.ItemType.Equals("Character", StringComparison.OrdinalIgnoreCase) == (CollectionFilter.SelectedIndex != 1)).ToList();
        CollectionList.ItemsSource = shown;
        LblCollection.Text = $"{shown.Count} different, {shown.Sum(e => e.Count):N0} pulled. Counts only saved pulls, not gifts or older copies. Select one to see its pulls.";
    }

    private void Tile_Click(object? sender, RoutedEventArgs e) => OpenHistory(rank: 3, search: (string)((Button)sender!).Tag!);
    private void BtnAllFours_Click(object? sender, RoutedEventArgs e) => OpenHistory(rank: 2, banner: (BannerList.SelectedItem as BannerStats)?.Name);

    private void OpenHistory(int rank, string search = "", string? banner = null)
    {
        RankFilter.SelectedIndex = rank;
        TypeFilter.SelectedIndex = 0;
        BannerFilter.SelectedItem = banner ?? "All banners";
        TxtSearch.Text = search;
        Tabs.SelectedIndex = 1;
    }

    // --- Planner ---

    private void FillPlan()
    {
        bool weapon = PlanBanner.SelectedIndex == 1;
        var b = _stats.FirstOrDefault(s => s.Definition.Code == (weapon ? "302" : "301"));
        _filling = true;
        NumPity.Maximum = weapon ? 79 : 89;
        NumPity.Value = Math.Min(b?.FivePity ?? 0, (int)NumPity.Maximum);
        ChkGuaranteed.Content = weapon ? "I have 1 Fate Point for this weapon" : "My next 5★ is guaranteed (last 50/50 was lost)";
        ChkGuaranteed.IsChecked = !weapon && b?.NextGuaranteed == true;
        LblPlanNote.Text = weapon
            ? "Uses community-measured soft pity, 75% for a featured weapon and an even split between the two. Fate Points reset when the banner ends."
            : "Uses community-measured soft pity and the official 55% average that includes Capturing Radiance.";
        _filling = false;
        ShowPlan();
    }

    private void ShowPlan()
    {
        if (_filling) return;
        bool weapon = PlanBanner.SelectedIndex == 1;
        static int V(NumericUpDown n) => (int)(n.Value ?? n.Minimum);
        int copies = Math.Max(V(NumCopies), 1);
        long primos = V(NumPrimos) + V(NumDays) * (ChkWelkin.IsChecked == true ? 150L : 60L);
        int pulls = (int)(primos / 160) + V(NumFates);
        var chances = WishPlanner.Chances(weapon, V(NumPity), ChkGuaranteed.IsChecked == true, copies);
        double chance = chances[Math.Min(pulls, chances.Length - 1)];
        int worst = WishPlanner.Worst(weapon, V(NumPity), ChkGuaranteed.IsChecked == true, copies);

        LblPlanBudget.Text = $"You'll have {pulls:N0} {(pulls == 1 ? "pull" : "pulls")}.";
        LblPlanChance.Text = pulls >= worst ? "100%" : chance > 0.99 ? ">99%" : chance is > 0 and < 0.01 ? "<1%" : $"{chance * 100:F0}%";
        LblPlanGoal.Text = $"chance to get {(copies == 1 ? "the" : $"{copies} copies of the")} {(weapon ? "weapon you chose" : "featured character")}";
        PlanBar.Value = chance * 100;
        StatLine Step(string label, int need) => new(label, $"{need} pulls" + (need > pulls ? $", {(need - pulls) * 160L:N0} Primogems short" : ", covered"));
        PlanSteps.ItemsSource = new[] { Step("50% chance", WishPlanner.PullsFor(chances, 0.5)), Step("90% chance", WishPlanner.PullsFor(chances, 0.9)), Step("Certain", worst) };
    }

    // --- Syncing ---

    private enum Mood { Busy, Good, Bad }

    private void ShowStatus(string text, Mood mood)
    {
        StatusBanner.IsVisible = true;
        StatusDot.Fill = mood == Mood.Good ? Rarity.Good : mood == Mood.Bad ? Rarity.Bad : Rarity.Text(5);
        LblStatus.Text = text;
        BtnDismiss.IsVisible = _syncCts == null;
    }

    private void BtnDismiss_Click(object? sender, RoutedEventArgs e) => StatusBanner.IsVisible = false;

    /// <summary>Opening Wish History in the game rewrites its web cache. That is the signal that new pulls can be read.</summary>
    private async Task AutoSyncAsync()
    {
        if (!AppData.AllowBackgroundWork || !CompanionState.Current.AutoSync || !_readable || _syncCts != null || !_install.IsValid) return;
        try
        {
            string path = _install.GamePath;
            var (_, _, updated) = await Task.Run(() => WishHistoryService.FindLatestCacheFile(path));
            if (updated is not { } u || u == _cacheTried || u <= (_db.LastSynced ?? DateTime.MinValue) || u < DateTime.Now.AddHours(-24)) return;
            if (DateTime.Now - u < TimeSpan.FromSeconds(5)) return; // still being written; the timer comes back
            _cacheTried = u;
            var link = await Task.Run(() => WishHistoryService.ExtractUrl(path));
            if (link.Success) await RunSyncAsync(link.Candidates, quiet: true);
        }
        catch (Exception ex) { App.Logger.Info($"Automatic wish sync: {ex.Message}"); }
    }

    private async void BtnSync_Click(object? sender, RoutedEventArgs e) => await SyncFromGameAsync();

    private async Task SyncFromGameAsync()
    {
        if (!_install.IsValid)
        {
            ShowStatus("Choose your game folder first, or use More, Sync from a pasted link.", Mood.Bad);
            return;
        }
        var link = await Task.Run(() => WishHistoryService.ExtractUrl(_install.GamePath));
        if (link.Success) await RunSyncAsync(link.Candidates, quiet: false);
        else ShowStatus(link.Message, Mood.Bad);
    }

    private async void BtnSyncPaste_Click(object? sender, RoutedEventArgs e)
    {
        string url = (TxtPasteUrl.Text ?? "").Trim();
        if (url.Length == 0) { ShowStatus("Paste a wish history link first.", Mood.Bad); return; }
        PastePanel.IsVisible = false;
        TxtPasteUrl.Text = "";
        await RunSyncAsync([url], quiet: false);
    }

    private async Task RunSyncAsync(IReadOnlyList<string> urls, bool quiet)
    {
        if (_syncCts != null || !_readable) return;
        _syncCts = new CancellationTokenSource();
        BtnSync.IsVisible = false;
        BtnCancel.IsVisible = true;
        string text = ""; Mood mood = Mood.Good; bool show = !quiet;
        try
        {
            var progress = new Progress<string>(m => { if (_syncCts != null && !quiet) ShowStatus(m, Mood.Busy); });
            var r = await WishTrackerService.SyncAsync(urls, _db, progress, _syncCts.Token);
            if (r.Error != null) (text, mood) = (r.Error, Mood.Bad);
            else
            {
                if (r.Uid != null) _uid = r.Uid;
                Refresh();
                text = r.Added == 0 ? "Up to date. No new pulls." : $"Added {r.Added:N0} new {(r.Added == 1 ? "pull" : "pulls")}.";
                show |= r.Added > 0;
            }
        }
        catch (OperationCanceledException) when (_syncCts.IsCancellationRequested) { (text, mood) = ("Sync cancelled. Your saved history is unchanged.", Mood.Busy); }
        catch (Exception ex) { (text, mood) = ($"Sync failed: {ex.Message} Your saved history is unchanged.", Mood.Bad); }
        finally
        {
            _syncCts.Dispose();
            _syncCts = null;
            BtnSync.IsVisible = true;
            BtnCancel.IsVisible = false;
        }
        App.Logger.Info($"Wish sync{(quiet ? " (automatic)" : "")}: {text}");
        if (show) ShowStatus(text, mood);
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e) => _syncCts?.Cancel();

    // --- Menu ---

    private void MenuAuto_Click(object? sender, RoutedEventArgs e)
    {
        CompanionState.Current.AutoSync = MenuAuto.IsChecked;
        CompanionState.Current.Save();
        _ = AutoSyncAsync();
    }

    private async void MenuFull_Click(object? sender, RoutedEventArgs e)
    {
        if (_syncCts != null) return;
        _db.NeedsFullCheck = true;
        await SyncFromGameAsync();
    }

    private void MenuPaste_Click(object? sender, RoutedEventArgs e) { PastePanel.IsVisible = true; TxtPasteUrl.Focus(); }
    private void BtnClosePaste_Click(object? sender, RoutedEventArgs e) => PastePanel.IsVisible = false;

    private async void MenuCopyUrl_Click(object? sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) { ShowStatus("Choose your game folder first.", Mood.Bad); return; }
        var res = await Task.Run(() => WishHistoryService.ExtractUrl(_install.GamePath));
        if (res.Url == null) { ShowStatus(res.Message, Mood.Bad); return; }
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(res.Url);
        ShowStatus("Wish link copied. Anyone who has it can read your wish history until it expires, so only paste it into sites you trust.", Mood.Good);
    }

    private async void MenuImport_Click(object? sender, RoutedEventArgs e)
    {
        if (_syncCts != null || !_readable || TopLevel.GetTopLevel(this) is not { } top) return;
        var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a UIGF wish history file", FileTypeFilter = [new FilePickerFileType("Wish history (JSON)") { Patterns = ["*.json"] }]
        });
        if (picked.Count == 0) return;
        try
        {
            await using var stream = await picked[0].OpenReadAsync();
            var items = WishExchange.FromUigf(await new StreamReader(stream).ReadToEndAsync());
            if (_syncCts != null) return; // an automatic sync started while the picker was open
            int added = WishExchange.Merge(_db, items);
            if (!_db.Items.Any(i => i.Uid == _uid)) _uid = WishAnalysis.Accounts(_db).FirstOrDefault() ?? "";
            Refresh();
            ShowStatus($"Imported {added:N0} new pulls. {items.Count - added:N0} were already saved.", Mood.Good);
        }
        catch (Exception ex) { ShowStatus($"Import failed: {ex.Message}", Mood.Bad); }
    }

    private async void MenuExport_Click(object? sender, RoutedEventArgs e) => await ExportAsync("wish-history.json", () => WishExchange.ToUigf(_db));
    private async void MenuCsv_Click(object? sender, RoutedEventArgs e) => await ExportAsync("wish-history.csv", () => WishExchange.ToCsv(_stats));

    private async Task ExportAsync(string name, Func<string> content)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Export wish history", SuggestedFileName = name });
        if (file == null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await stream.WriteAsync(new UTF8Encoding(name.EndsWith(".csv")).GetPreamble().Concat(Encoding.UTF8.GetBytes(content())).ToArray());
            ShowStatus($"Exported to {file.Name}.", Mood.Good);
        }
        catch (Exception ex) { ShowStatus($"Export failed: {ex.Message}", Mood.Bad); }
    }

    private async void MenuClear_Click(object? sender, RoutedEventArgs e)
    {
        if (_syncCts != null || !_readable) return;
        if (await Dialog.ShowAsync(this, "Clear saved history?",
                "This removes every saved pull of every account. HoYoverse can only give back the last 12 months; anything older is lost. Export first if you want to keep it.",
                "Clear history", cancel: "Keep it") != DialogChoice.Primary || _syncCts != null) return;
        try
        {
            var empty = new WishDatabase { LastSynced = DateTime.Now }; // or the next automatic sync would bring it straight back
            WishTrackerService.Save(empty);
            _db = empty;
            _uid = "";
            Refresh();
            ShowStatus("History cleared.", Mood.Good);
        }
        catch (Exception ex) { ShowStatus($"Couldn't clear the history: {ex.Message}", Mood.Bad); }
    }
}

internal static class WishItemExtensions
{
    /// <summary>Accounts with their pull counts, plus the selected one even when it is empty.</summary>
    public static List<(string Uid, int Pulls)> CountBy(this List<WishItem> items, string selected)
    {
        var list = items.GroupBy(i => i.Uid).Select(g => (g.Key, g.Count())).OrderByDescending(g => g.Item2).ToList();
        if (list.All(a => a.Key != selected)) list.Add((selected, 0));
        return list;
    }
}
