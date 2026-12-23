using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace SlimmerLauncher;

/// <summary>A character or weapon on the rarity-coloured tile the game uses. Shows the initial until the picture arrives.</summary>
public sealed class Portrait : Control
{
    public static readonly StyledProperty<IconSlot?> SlotProperty = AvaloniaProperty.Register<Portrait, IconSlot?>(nameof(Slot));
    public static readonly StyledProperty<int> RankProperty = AvaloniaProperty.Register<Portrait, int>(nameof(Rank), 3);
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<Portrait, double>(nameof(Radius), 10);

    private static readonly IBrush Five = Tile("#8A5A2B", "#D9A24E"), Four = Tile("#54467F", "#A37FCB"), Three = Tile("#435A80", "#6594BC");
    private bool _attached;

    static Portrait() => AffectsRender<Portrait>(SlotProperty, RankProperty, RadiusProperty);

    public Portrait() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

    public IconSlot? Slot { get => GetValue(SlotProperty); set => SetValue(SlotProperty, value); }
    public int Rank { get => GetValue(RankProperty); set => SetValue(RankProperty, value); }
    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    private static IBrush Tile(string top, string bottom) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse(top), 0), new GradientStop(Color.Parse(bottom), 1) }
    };

    // Slots outlive the control, so only listen while on screen.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        if (Slot != null) Slot.Changed += InvalidateVisual;
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (Slot != null) Slot.Changed -= InvalidateVisual;
        _attached = false;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != SlotProperty || !_attached) return;
        if (change.OldValue is IconSlot old) old.Changed -= InvalidateVisual;
        if (change.NewValue is IconSlot now) now.Changed += InvalidateVisual;
    }

    public override void Render(DrawingContext c)
    {
        var area = new Rect(Bounds.Size);
        using var _ = c.PushClip(new RoundedRect(area, Radius));
        c.FillRectangle(Rank == 5 ? Five : Rank == 4 ? Four : Three, area);
        if (Slot?.Image is { } img)
        {
            double scale = Math.Min(area.Width / img.Size.Width, area.Height / img.Size.Height);
            var size = img.Size * scale;
            c.DrawImage(img, new Rect(img.Size), new Rect((area.Width - size.Width) / 2, (area.Height - size.Height) / 2, size.Width, size.Height));
        }
        else if (Slot?.Name is { Length: > 0 } name)
        {
            var t = new FormattedText(name[..1], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, weight: FontWeight.SemiBold), area.Height * 0.42, Brushes.White);
            c.DrawText(t, new Point((area.Width - t.Width) / 2, (area.Height - t.Height) / 2));
        }
    }
}
