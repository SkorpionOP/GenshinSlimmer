using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace SlimmerLauncher.Views;

public partial class ActivityView : UserControl
{
    // Entries look like "[12:34:56] text".
    public static readonly FuncValueConverter<string, string> TimeOf = new(s => s is ['[', ..] && s.IndexOf(']') is > 0 and var end ? s[1..end] : "");
    public static readonly FuncValueConverter<string, string> TextOf = new(s => s is ['[', ..] && s.IndexOf(']') is > 0 and var end ? s[(end + 1)..].Trim() : s ?? "");

    public ActivityView()
    {
        InitializeComponent();
        BtnShortcut.IsVisible = !Platform.IsMac;
        LblAbout.Text = $"SlimmerLauncher {Program.Version}";
        LogList.ItemsSource = App.Logger.Entries;
        App.Logger.EntryAdded += _ => Dispatcher.UIThread.Post(LogScroll.ScrollToEnd, DispatcherPriority.Background);
    }

    private async void BtnShortcut_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            App.Logger.Info($"Shortcut created: {Platform.CreateDesktopShortcut()}");
            await Dialog.ShowAsync(this, "Shortcut added", "SlimmerLauncher is on your desktop.");
        }
        catch (Exception ex)
        {
            App.Logger.Info($"Shortcut failed: {ex.Message}");
            await Dialog.ShowAsync(this, "Couldn't add the shortcut", ex.Message);
        }
    }

    private void BtnClear_Click(object? sender, RoutedEventArgs e) => App.Logger.Clear();
    private void BtnGitHub_Click(object? sender, RoutedEventArgs e) => GameGuard.Open("https://github.com/SkorpionOP/GenshinSlimmer");
    private void BtnLogs_Click(object? sender, RoutedEventArgs e) =>
        GameGuard.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher"));
}
