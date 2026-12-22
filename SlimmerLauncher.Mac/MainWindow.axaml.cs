using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher;

public partial class MainWindow : Window
{
    public string CurrentGamePath { get; private set; } = "";
    public GameInstallStatus CurrentInstall { get; private set; } = new() { IsValid = false };

    public MainWindow()
    {
        InitializeComponent();
        App.Logger.AttachDispatcher(Dispatcher.UIThread);

        Control[] pages = [LauncherPage, SlimmerPage, RevisionsPage, LogsPage];
        NavList.SelectionChanged += (_, _) =>
        {
            for (int i = 0; i < pages.Length; i++) pages[i].IsVisible = i == NavList.SelectedIndex;
        };
        TxtGamePath.LostFocus += (_, _) =>
        {
            if (!string.Equals(TxtGamePath.Text?.Trim() ?? "", CurrentGamePath, StringComparison.Ordinal)) RefreshAllViews();
        };
        Closing += (_, e) =>
        {
            if (!LauncherPage.IsUpdating) return;
            e.Cancel = true;
            NavList.SelectedIndex = 0;
            _ = Dialog.ShowAsync(this, "Update In Progress", "Cancel the update first. Verified files stay staged, so it resumes where it stopped.");
        };

        CurrentGamePath = GameLocatorService.AutoDetectGamePath() ?? "";
        TxtGamePath.Text = CurrentGamePath;

        App.Logger.Info("SlimmerLauncher v1.1 for macOS (GenshinSlimmer v15 Engine) initialized.");
        App.Logger.Info(CurrentGamePath.Length > 0
            ? $"Detected Genshin Impact directory: {CurrentGamePath}"
            : "No game folder found in Yaagl's settings. Click Browse... and select the folder that contains GenshinImpact.exe.");

        RefreshAllViews();
    }

    public void RefreshAllViews()
    {
        CurrentGamePath = (TxtGamePath.Text ?? "").Trim().Trim('"');
        try
        {
            CurrentInstall = GameLocatorService.InspectInstall(CurrentGamePath);
        }
        catch (Exception ex)
        {
            App.Logger.Info($"Could not read the game folder: {ex.Message}");
            CurrentInstall = new GameInstallStatus { IsValid = false, GamePath = CurrentGamePath };
        }

        bool ok = CurrentInstall.IsValid;
        LblPathStatus.Text = ok ? $"Verified ({CurrentInstall.GameVersion})" : "Not Found";
        LblPathStatus.Foreground = Brush.Parse(ok ? "#3FB950" : "#FF7B72");
        BadgePathStatus.Background = Brush.Parse(ok ? "#12261E" : "#341A20");
        if (ok)
        {
            var (_, gender, skipUgc) = GameLocatorService.LoadSavedSettings();
            GameLocatorService.SaveSettings(CurrentGamePath, gender, skipUgc);
        }

        LauncherPage.BindInstall(CurrentInstall);
        SlimmerPage.BindInstall(CurrentInstall);
        RevisionsPage.BindInstall(CurrentInstall);
    }

    private async void BtnBrowse_Click(object? sender, RoutedEventArgs e)
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select the folder that contains GenshinImpact.exe"
        });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
        {
            TxtGamePath.Text = path;
            RefreshAllViews();
        }
    }

    private void BtnRefreshAll_Click(object? sender, RoutedEventArgs e) => RefreshAllViews();
    private void BtnKofi_Click(object? sender, RoutedEventArgs e) => GameGuard.Open("https://ko-fi.com/dnullptr");
    private void BtnPaypal_Click(object? sender, RoutedEventArgs e) => GameGuard.Open("https://paypal.me/dnullptr");
}
