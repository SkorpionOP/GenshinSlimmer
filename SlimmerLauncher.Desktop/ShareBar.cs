using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SlimmerLauncher;

/// <summary>A rounded track filled by coloured shares. Values are fractions of the whole; the rest stays empty.</summary>
public sealed class ShareBar : Control
{
    private static readonly IBrush Track = new SolidColorBrush(Color.Parse("#33FFFFFF"));

    public static readonly StyledProperty<IReadOnlyList<Share>?> SharesProperty =
        AvaloniaProperty.Register<ShareBar, IReadOnlyList<Share>?>(nameof(Shares));

    static ShareBar() => AffectsRender<ShareBar>(SharesProperty);

    public IReadOnlyList<Share>? Shares
    {
        get => GetValue(SharesProperty);
        set => SetValue(SharesProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        using var _ = context.PushClip(new RoundedRect(area, area.Height / 2));
        context.FillRectangle(Track, area);
        double x = 0;
        foreach (var share in Shares ?? [])
        {
            if (share.Fraction <= 0) continue;
            double w = Math.Max(share.Fraction * area.Width, 2); // keep tiny regions visible
            context.FillRectangle(share.Brush, new Rect(x, 0, Math.Max(w - 1.5, 1), area.Height));
            x += w;
        }
    }
}

public sealed record Share(double Fraction, IBrush Brush, string Label = "", long Bytes = 0, bool Dim = false);
