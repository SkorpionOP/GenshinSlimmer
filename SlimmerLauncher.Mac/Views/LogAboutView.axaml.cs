using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace SlimmerLauncher.Views;

public partial class LogAboutView : UserControl
{
    public LogAboutView()
    {
        InitializeComponent();
        LogList.ItemsSource = App.Logger.Entries;
        App.Logger.EntryAdded += _ => Dispatcher.UIThread.Post(LogScroll.ScrollToEnd, DispatcherPriority.Background);
    }

    private void BtnClearLog_Click(object? sender, RoutedEventArgs e) => App.Logger.Clear();
    private void BtnGitHub_Click(object? sender, RoutedEventArgs e) => GameGuard.Open("https://github.com/dnullptr/GenshinSlimmer");
    private void BtnOpenLogs_Click(object? sender, RoutedEventArgs e) =>
        GameGuard.Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher"));
}
