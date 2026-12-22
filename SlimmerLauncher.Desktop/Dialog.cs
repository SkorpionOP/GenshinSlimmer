using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace SlimmerLauncher;

public enum DialogChoice { Cancel, Primary, Secondary }

/// <summary>Modal prompt drawn inside the window. Prompts queue up, so two can never cover each other.</summary>
public static class Dialog
{
    private static readonly SemaphoreSlim OneAtATime = new(1);

    public static async Task<DialogChoice> ShowAsync(Visual owner, string title, string message,
        string? primary = null, string? secondary = null, string cancel = "OK")
    {
        if (TopLevel.GetTopLevel(owner) is not MainWindow window) return DialogChoice.Cancel;
        await OneAtATime.WaitAsync();
        try
        {
            var answer = new TaskCompletionSource<DialogChoice>();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            void Add(string? text, DialogChoice choice, bool main = false)
            {
                if (text == null) return;
                var b = new Button { Content = text, MinWidth = 96, IsDefault = choice == DialogChoice.Primary, IsCancel = choice == DialogChoice.Cancel };
                if (main) b.Classes.Add("main");
                b.Click += (_, _) => answer.TrySetResult(choice);
                buttons.Children.Add(b);
            }
            Add(cancel, DialogChoice.Cancel, main: primary == null);
            Add(secondary, DialogChoice.Secondary);
            Add(primary, DialogChoice.Primary, main: true);

            var heading = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap };
            heading.Classes.Add("title");
            var card = new Glass
            {
                Width = 480,
                Radius = 24,
                Tint = Color.Parse("#FFFFFFFF"),
                Padding = new Thickness(30, 26),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    Spacing = 12,
                    Children = { heading, new TextBlock { Text = message, FontSize = 14, LineHeight = 21, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#5E4B51")) }, buttons }
                }
            };
            var overlay = new Panel { Background = new SolidColorBrush(Color.Parse("#663A242B")), Children = { card } };
            overlay.Classes.Add("page");
            KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
            window.DialogHost.Children.Add(overlay);
            buttons.Children[^1].Focus();
            try { return await answer.Task; }
            finally { window.DialogHost.Children.Remove(overlay); }
        }
        finally { OneAtATime.Release(); }
    }
}
