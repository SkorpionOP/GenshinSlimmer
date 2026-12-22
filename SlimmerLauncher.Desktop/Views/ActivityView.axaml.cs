using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace SlimmerLauncher.Views;

public partial class ActivityView : UserControl
{
    public ActivityView()
    {
        InitializeComponent();
        BtnShortcut.IsVisible = !Platform.IsMac;
        LblAbout.Text = $"SlimmerLauncher {Program.Version}, by @dnullptr. Hotfix recovery by @DarRahman." + (Platform.IsMac ? " Yaagl by 3Shain and contributors." : "");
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
    private void BtnGitHub_Click(object? sender, RoutedEventArgs e) => GameGuard.Open("https://github.com/dnullptr/GenshinSlimmer");
    private void BtnKofi_Click(object? sender, RoutedEventArgs e) => GameGuard.Open("https://ko-fi.com/dnullptr");
    private void BtnPaypal_Click(object? sender, RoutedEventArgs e) => GameGuard.Open("https://paypal.me/dnullptr");
    private void BtnLogs_Click(object? sender, RoutedEventArgs e) =>
        GameGuard.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher"));
}
