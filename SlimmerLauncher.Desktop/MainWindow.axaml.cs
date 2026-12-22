using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher;

public partial class MainWindow : Window
{
    private int _scanId;

    public GameInstallStatus Install { get; private set; } = new() { IsValid = false };
    public string GamePath => Install.GamePath;

    public MainWindow()
    {
        InitializeComponent();
        App.MainWin = this;
        App.Logger.AttachDispatcher(Dispatcher.UIThread);

        // The empty strip on top is the title bar: the system draws its window buttons there and the rest drags the window.
        Header.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else BeginMoveDrag(e);
        };
        PropertyChanged += (_, e) => { if (e.Property == OffScreenMarginProperty) Root.Margin = OffScreenMargin; };

        Control[] pages = [PlayPage, SpacePage, HotfixPage, WishPage, ActivityPage];
        NavList.SelectionChanged += (_, _) =>
        {
            for (int i = 0; i < pages.Length; i++) pages[i].IsVisible = i == NavList.SelectedIndex;
        };
        TxtGamePath.LostFocus += (_, _) => ApplyTypedPath();
        TxtGamePath.KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyTypedPath(); };
        // Nothing moves while another window (such as the game) is in front.
        Activated += (_, _) => SetMotion(true);
        Deactivated += (_, _) => SetMotion(false);
        Closing += (_, e) =>
        {
            if (!PlayPage.IsUpdating) return;
            e.Cancel = true;
            ShowPage(0);
            _ = Dialog.ShowAsync(this, "An update is running", "Cancel it before closing. Finished files are kept, so the update resumes where it stopped.");
        };

        App.Logger.Info($"SlimmerLauncher {Program.Version} started.");
        SetGamePath(GameLocatorService.AutoDetectGamePath() ?? "");
        App.Logger.Info(Install.IsValid ? $"Game folder: {GamePath}" : "Game folder not found automatically.");
    }

    private void SetMotion(bool on)
    {
        Sparks.Running = on;
        PlayPage.Classes.Set("alive", on);
    }

    public void ShowPage(int index) => NavList.SelectedIndex = index;

    public void SetGamePath(string path)
    {
        TxtGamePath.Text = path;
        RefreshAll();
    }

    private void ApplyTypedPath()
    {
        if ((TxtGamePath.Text ?? "").Trim() != GamePath) RefreshAll();
    }

    /// <summary>Re-reads the install and updates every page.</summary>
    public async void RefreshAll()
    {
        if (PlayPage.IsUpdating) return;
        string path = (TxtGamePath.Text ?? "").Trim().Trim('"');
        try { Install = GameLocatorService.InspectInstall(path); }
        catch (Exception ex)
        {
            App.Logger.Info($"Could not read the game folder: {ex.Message}");
            Install = new GameInstallStatus { IsValid = false, GamePath = path };
        }

        LblPathStatus.Text = Install.IsValid ? $"Genshin Impact {Install.GameVersion} found."
            : path.Length == 0 ? "Choose the folder that contains GenshinImpact.exe."
            : "No game in this folder. Choose the one that contains GenshinImpact.exe.";
        BtnOpenFolder.IsEnabled = Install.IsValid;
        if (Install.IsValid)
        {
            var (_, gender, skipUgc) = GameLocatorService.LoadSavedSettings();
            GameLocatorService.SaveSettings(path, gender, skipUgc);
        }

        PlayPage.BindInstall(Install);
        HotfixPage.BindInstall(Install);
        WishPage.BindInstall(Install);

        int scan = ++_scanId;
        StorageScan? storage = null;
        if (Install.IsValid)
        {
            try
            {
                var selection = SpacePage.CurrentSelection();
                storage = await Task.Run(() => StorageScan.Run(path, selection));
            }
            catch (Exception ex) { App.Logger.Info($"Storage scan failed: {ex}"); }
            if (scan != _scanId) return; // a newer refresh superseded this one
        }
        PlayPage.BindStorage(storage);
        SpacePage.Bind(Install, storage);
    }

    public async Task ChooseFolderAsync()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder that contains GenshinImpact.exe" });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path) SetGamePath(path);
    }

    private async void BtnBrowse_Click(object? sender, RoutedEventArgs e) => await ChooseFolderAsync();
    private void BtnRefresh_Click(object? sender, RoutedEventArgs e) => RefreshAll();
    private void BtnOpenFolder_Click(object? sender, RoutedEventArgs e) => GameGuard.Open(GamePath);
}
