using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace SlimmerLauncher;

public enum DialogChoice { Cancel, Primary, Secondary }

/// <summary>Small modal prompt; the macOS counterpart of WinUI's ContentDialog.</summary>
public static class Dialog
{
    public static async Task<DialogChoice> ShowAsync(Visual owner, string title, string message,
        string? primary = null, string? secondary = null, string cancel = "OK")
    {
        if (TopLevel.GetTopLevel(owner) is not Window parent) return DialogChoice.Cancel;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var window = new Window
        {
            Title = title,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#161B22")),
            Content = new StackPanel
            {
                Margin = new Thickness(22, 20),
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = message, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#C9D1D9")) },
                    buttons
                }
            }
        };

        void Add(string? text, DialogChoice choice, string? style = null)
        {
            if (text == null) return;
            var b = new Button { Content = text, IsDefault = choice == DialogChoice.Primary, IsCancel = choice == DialogChoice.Cancel };
            if (style != null) b.Classes.Add(style);
            b.Click += (_, _) => window.Close(choice);
            buttons.Children.Add(b);
        }

        Add(cancel, DialogChoice.Cancel);
        Add(secondary, DialogChoice.Secondary);
        Add(primary, DialogChoice.Primary, "blue");

        return await window.ShowDialog<DialogChoice?>(parent) ?? DialogChoice.Cancel;
    }
}
