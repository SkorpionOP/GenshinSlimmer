using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;

namespace SlimmerLauncher;

/// <summary>
/// Full-bleed vibrant twilight landscape artwork with a pre-blurred refraction copy
/// used by <see cref="Glass"/> for authentic iOS 26 Liquid Glass optics.
/// </summary>
public sealed class Sky : Control
{
    private const double Shrink = 20;
    private static Bitmap? _artwork;
    private static bool _artworkLoaded;
    private static bool _lightMode;
    private RenderTargetBitmap? _blurred;

    public static bool IsLightMode
    {
        get => _lightMode;
        set => _lightMode = value;
    }

    public event Action? Changed;
    public RenderTargetBitmap? Blurred => _blurred;

    public void RefreshTheme()
    {
        var size = Bounds.Size;
        if (size.Width >= 1 && size.Height >= 1) RebuildBlur(size);
        InvalidateVisual();
        Changed?.Invoke();
    }

    private static Bitmap? GetArtwork()
    {
        if (_artworkLoaded) return _artwork;
        _artworkLoaded = true;
        try { _artwork = new Bitmap(AssetLoader.Open(new Uri("avares://SlimmerLauncher/Assets/backdrop.png"))); }
        catch { _artwork = null; }
        return _artwork;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var size = e.NewSize;
        if (size.Width < 1 || size.Height < 1) return;
        RebuildBlur(size);
        Changed?.Invoke();
    }

    private void RebuildBlur(Size size)
    {
        var old = _blurred;
        var pixels = new PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width / Shrink)), Math.Max(1, (int)Math.Ceiling(size.Height / Shrink)));
        _blurred = new RenderTargetBitmap(pixels);
        using (var c = _blurred.CreateDrawingContext())
        using (c.PushTransform(Matrix.CreateScale(pixels.Width / size.Width, pixels.Height / size.Height)))
            Paint(c, size, false);
        old?.Dispose();
    }

    public override void Render(DrawingContext context) => Paint(context, Bounds.Size, true);

    private static void Paint(DrawingContext c, Size s, bool details)
    {
        var all = new Rect(s);
        if (GetArtwork() is { } art)
        {
            double imgW = art.PixelSize.Width, imgH = art.PixelSize.Height;
            double scale = Math.Max(s.Width / imgW, s.Height / imgH);
            double drawW = imgW * scale, drawH = imgH * scale;
            var dest = new Rect((s.Width - drawW) / 2, (s.Height - drawH) / 2, drawW, drawH);
            using (c.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = details ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.MediumQuality }))
                c.DrawImage(art, new Rect(0, 0, imgW, imgH), dest);

            // Subtle veil adjusts cleanly for Dark vs Light Liquid Glass mode.
            c.FillRectangle(new SolidColorBrush(Color.Parse(_lightMode ? "#A8F8EFF5" : "#5C120B24")), all);
            return;
        }

        // Rich twilight gradient fallback.
        c.FillRectangle(Vertical(("#141232", 0), ("#3A1D56", 0.38), ("#8C2F5C", 0.68), ("#E06D58", 0.88), ("#F5B16D", 1)), all);
        Glow(c, s, 0.25, 0.20, 0.45, 0.42, "#5D3FD3", 0.45);
        Glow(c, s, 0.78, 0.56, 0.46, 0.42, "#E84A72", 0.48);
        Glow(c, s, 0.50, 0.90, 0.52, 0.28, "#FFAF5C", 0.44);
    }

    private static void Glow(DrawingContext c, Size s, double x, double y, double rx, double ry, string colour, double strength)
    {
        var col = Color.Parse(colour);
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(255 * strength), col.R, col.G, col.B), 0),
                new GradientStop(Color.FromArgb((byte)(90 * strength), col.R, col.G, col.B), 0.55),
                new GradientStop(Color.FromArgb(0, col.R, col.G, col.B), 1)
            },
            RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative)
        };
        c.DrawEllipse(brush, null, new Point(x * s.Width, y * s.Height), rx * s.Width, ry * s.Height);
    }

    private static LinearGradientBrush Vertical(params (string Colour, double At)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative) };
        foreach (var (colour, at) in stops) b.GradientStops.Add(new GradientStop(Color.Parse(colour), at));
        return b;
    }
}

/// <summary>
/// Authentic iOS 26 Liquid Glass surface: true blurred backdrop refraction, crystal-clear
/// translucent tint, convex top specular sheen, subtle inner glass hairline, and prismatic rim.
/// </summary>
public sealed class Glass : Decorator
{
    // Dark ink rather than white: white glass over this artwork left the text unreadable.
    private static readonly Color DarkTint = Color.Parse("#C21A1230"), LightTint = Color.Parse("#D6FFFAFC");
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<Glass, double>(nameof(Radius), 26);
    public static readonly StyledProperty<Color> TintProperty = AvaloniaProperty.Register<Glass, Color>(nameof(Tint), DarkTint);

    private static readonly IBrush ConvexSheen = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.2, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#1CFFFFFF"), 0),
            new GradientStop(Color.Parse("#08FFFFFF"), 0.30),
            new GradientStop(Color.Parse("#00FFFFFF"), 0.58),
            new GradientStop(Color.Parse("#120A0514"), 1)
        }
    };

    private static readonly IPen OuterRim = new Pen(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#66FFFFFF"), 0),
            new GradientStop(Color.Parse("#2EFFFFFF"), 0.32),
            new GradientStop(Color.Parse("#22FFB8CC"), 0.65),
            new GradientStop(Color.Parse("#44FFFFFF"), 1)
        }
    }, 1.35);

    private static readonly IPen InnerHairline = new Pen(new SolidColorBrush(Color.Parse("#22FFFFFF")), 0.8);
    private static readonly IPen AmbientShadow = new Pen(new SolidColorBrush(Color.Parse("#260C0518")), 2.5);

    private Sky? _sky;
    private Point _origin;

    static Glass() => AffectsRender<Glass>(RadiusProperty, TintProperty);

    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }
    public Color Tint { get => GetValue(TintProperty); set => SetValue(TintProperty, value); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _sky = (e.Root as Visual)?.GetVisualDescendants().OfType<Sky>().FirstOrDefault();
        if (_sky != null) _sky.Changed += InvalidateVisual;
        LayoutUpdated += FollowScroll;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_sky != null) _sky.Changed -= InvalidateVisual;
        _sky = null;
        LayoutUpdated -= FollowScroll;
        base.OnDetachedFromVisualTree(e);
    }

    private void FollowScroll(object? sender, EventArgs e)
    {
        if (_sky == null || this.TranslatePoint(default, _sky) is not { } p || p == _origin) return;
        _origin = p;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        if (area.Width <= 0 || area.Height <= 0) return;

        var outer = area.Deflate(0.7);
        double Radius = Math.Min(this.Radius, outer.Height / 2); // a larger radius would draw an ellipse
        var shadowRect = new Rect(outer.X, outer.Y + 3, outer.Width, outer.Height);
        context.DrawRectangle(null, AmbientShadow, shadowRect, Radius, Radius);

        var clip = new RoundedRect(outer, Radius);
        using (context.PushClip(clip))
        {
            if (_sky?.Blurred is { } blurred)
                using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                    context.DrawImage(blurred, new Rect(blurred.Size), new Rect(_sky.Bounds.Size).Translate(-_origin));

            var effectiveTint = Sky.IsLightMode && Tint == DarkTint
                ? LightTint
                : Tint;
            context.FillRectangle(new SolidColorBrush(effectiveTint), outer);
            context.FillRectangle(ConvexSheen, outer);
        }

        context.DrawRectangle(null, OuterRim, outer, Radius, Radius);
        context.DrawRectangle(null, InnerHairline, outer.Deflate(1.5), Math.Max(0, Radius - 1.5), Math.Max(0, Radius - 1.5));
    }
}
