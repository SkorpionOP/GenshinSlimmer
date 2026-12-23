using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace SlimmerLauncher.Views;

public partial class TodayView : UserControl
{
    private const int MaxResin = 200, MinutesPerResin = 8;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(20) };
    private List<GiftCode>? _codes;
    private bool _loading;

    public TodayView()
    {
        InitializeComponent();
        CmbServer.ItemsSource = Servers.All;
        CmbServer.SelectionChanged += (_, _) =>
        {
            if (_loading || CmbServer.SelectedItem is not GameServer s) return;
            CompanionState.Current.Server = s.Name;
            CompanionState.Current.Save();
            Tick();
        };
        _clock.Tick += (_, _) => Tick();
    }

    /// <summary>Called whenever the page is shown or hidden; nothing runs in the background.</summary>
    public void SetActive(bool active, string uid)
    {
        if (!active) { _clock.Stop(); return; }
        _loading = true;
        CmbServer.SelectedItem = Servers.All.FirstOrDefault(s => s.Name == CompanionState.Current.Server) ?? Servers.FromUid(uid) ?? Servers.All[0];
        _loading = false;
        Tick();
        _clock.Start();
        if (_codes == null) _ = LoadCodesAsync();
    }

    public static int ResinNow(CompanionState s, DateTime utcNow) =>
        s.Resin < 0 ? 0 : s.Resin >= MaxResin ? s.Resin : (int)Math.Clamp(s.Resin + Math.Floor((utcNow - s.ResinAt).TotalMinutes / MinutesPerResin), 0, MaxResin);

    private void Tick()
    {
        var state = CompanionState.Current;
        var now = DateTime.UtcNow;
        int resin = ResinNow(state, now);
        LblResin.Text = state.Resin < 0 ? "?" : resin.ToString();
        ResinBar.Value = resin;
        LblResinFull.Text = state.Resin < 0 ? "Enter the resin you have now to see when it fills up."
            : resin >= MaxResin ? "Full. New resin is being wasted."
            : $"Full {When(state.ResinAt.AddMinutes((MaxResin - state.Resin) * MinutesPerResin).ToLocalTime())}.";

        var (day, week, month) = Servers.UntilReset(CmbServer.SelectedItem as GameServer ?? Servers.All[0], now);
        ResetList.ItemsSource = new[]
        {
            new StatLine("Daily", Span(day), "Commissions, bounties and daily check-ins"),
            new StatLine("Weekly", Span(week), "Trounce Domains, Battle Pass and weekly shops"),
            new StatLine("Monthly", Span(month), "Stardust Exchange fates")
        };
    }

    private static string When(DateTime t) => t.Date == DateTime.Today ? $"today at {t:HH:mm}" : t.Date == DateTime.Today.AddDays(1) ? $"tomorrow at {t:HH:mm}" : $"on {t:d MMM} at {t:HH:mm}";
    private static string Span(TimeSpan t) => t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" : t.TotalHours >= 1 ? $"{t.Hours}h {t.Minutes}m" : $"{t.Minutes}m";

    private void BtnResin_Click(object? sender, RoutedEventArgs e)
    {
        if (NumResin.Value is not { } v) return;
        (CompanionState.Current.Resin, CompanionState.Current.ResinAt) = ((int)v, DateTime.UtcNow);
        CompanionState.Current.Save();
        NumResin.Value = null;
        Tick();
    }

    private async void BtnCodes_Click(object? sender, RoutedEventArgs e) => await LoadCodesAsync();

    private async Task LoadCodesAsync()
    {
        if (!AppData.AllowBackgroundWork) return;
        BtnCodes.IsEnabled = false;
        LblCodes.Text = "Checking the Genshin Impact Wiki";
        try { ShowCodes(await CodeService.FetchAsync()); }
        catch (Exception ex)
        {
            LblCodes.Text = "Couldn't load codes. Check your connection, then check again.";
            App.Logger.Info($"Codes: {ex.Message}");
        }
        finally { BtnCodes.IsEnabled = true; }
    }

    internal void ShowCodes(List<GiftCode> codes)
    {
        _codes = codes;
        var used = CompanionState.Current.RedeemedCodes;
        var list = codes.Select(c => c with { Redeemed = used.Contains(c.Code) }).OrderBy(c => c.Redeemed).ToList();
        CodeList.ItemsSource = list;
        LblCodes.Text = list.Count == 0 ? "No active codes listed right now." : $"{list.Count(c => !c.Redeemed)} unused, from the Genshin Impact Wiki. Some may have run out.";
    }

    private void BtnMark_Click(object? sender, RoutedEventArgs e)
    {
        var code = (GiftCode)((Button)sender!).Tag!;
        var used = CompanionState.Current.RedeemedCodes;
        if (!used.Remove(code.Code)) used.Add(code.Code);
        CompanionState.Current.Save();
        ShowCodes(_codes ?? []);
    }

    private void BtnRedeem_Click(object? sender, RoutedEventArgs e) => GameGuard.Open(((GiftCode)((Button)sender!).Tag!).RedeemUrl);
}
