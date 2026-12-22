using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;

namespace SlimmerLauncher;

/// <summary>
/// Full-bleed painterly backdrop (using our bundled Nano Banana artwork when available,
/// with a warm gradient fallback). Keeps a tiny pre-blurred copy that <see cref="Glass"/>
/// stretches back up for silky, low-cost Liquid Glass refraction.
/// </summary>
public sealed class Sky : Control
{
    private const double Shrink = 18;
    private static Bitmap? _artwork;
    private static bool _artworkLoaded;
    private RenderTargetBitmap? _blurred;

    public event Action? Changed;
    public RenderTargetBitmap? Blurred => _blurred;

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
        var old = _blurred;
        var pixels = new PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width / Shrink)), Math.Max(1, (int)Math.Ceiling(size.Height / Shrink)));
        _blurred = new RenderTargetBitmap(pixels);
        using (var c = _blurred.CreateDrawingContext())
        using (c.PushTransform(Matrix.CreateScale(pixels.Width / size.Width, pixels.Height / size.Height)))
            Paint(c, size, false);
        old?.Dispose();
        Changed?.Invoke();
    }

    public override void Render(DrawingContext context) => Paint(context, Bounds.Size, true);

    private static void Paint(DrawingContext c, Size s, bool details)
    {
        var all = new Rect(s);
        if (GetArtwork() is { } art)
        {
            // Cover-fit preserving aspect ratio so the artwork fills every window shape cleanly.
            double imgW = art.PixelSize.Width, imgH = art.PixelSize.Height;
            double scale = Math.Max(s.Width / imgW, s.Height / imgH);
            double drawW = imgW * scale, drawH = imgH * scale;
            var dest = new Rect((s.Width - drawW) / 2, (s.Height - drawH) / 2, drawW, drawH);
            using (c.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = details ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.MediumQuality }))
                c.DrawImage(art, new Rect(0, 0, imgW, imgH), dest);

            // Delicate bright veil keeps dark ink effortlessly readable across the whole screen.
            c.FillRectangle(new SolidColorBrush(Color.Parse("#2BFCF7F3")), all);
            return;
        }

        // Fallback painterly gradient if backdrop.png isn't bundled yet.
        c.FillRectangle(Vertical(("#FCF8F4", 0), ("#F8EDE8", 0.52), ("#F1DCDB", 0.85), ("#E7C8CD", 1)), all);
        Glow(c, s, 0.78, 0.36, 0.44, 0.48, "#F2B6B0", 0.42);
        Glow(c, s, 0.22, 0.14, 0.38, 0.38, "#F7DFBE", 0.34);
        Glow(c, s, 0.52, 0.90, 0.48, 0.30, "#DE9FAD", 0.30);
        if (details)
        {
            var random = new Random(42);
            for (int i = 0; i < 42; i++)
            {
                double x = random.NextDouble() * s.Width, y = random.NextDouble() * s.Height * 0.76;
                double size = 0.8 + Math.Pow(random.NextDouble(), 4) * 2.2;
                double alpha = 0.18 + random.NextDouble() * 0.32;
                var colour = i % 3 == 0 ? Color.Parse("#C89340") : Color.Parse("#CE6D7E");
                c.DrawEllipse(new SolidColorBrush(colour, alpha), null, new Point(x, y), size, size);
            }
        }
        Ridge(c, s, 0.88, 0.11, 5, "#E9D1CE", "#E2C5C4");
        Ridge(c, s, 0.935, 0.08, 12, "#E1C2C1", "#D8B3B6");
        Ridge(c, s, 0.975, 0.06, 31, "#D5AEB2", "#CB9EA4");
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

    private static void Ridge(DrawingContext c, Size s, double level, double height, int seed, string top, string foot)
    {
        var random = new Random(seed);
        const int steps = 256;
        var h = new double[steps + 1];
        for (int i = 0; i <= steps; i += 32) h[i] = random.NextDouble();
        for (int step = 32; step > 1; step /= 2)
            for (int i = step / 2; i < steps; i += step)
                h[i] = (h[i - step / 2] + h[i + step / 2]) / 2 + (random.NextDouble() - 0.5) * step / 68.0;
        var g = new StreamGeometry();
        using (var path = g.Open())
        {
            path.BeginFigure(new Point(0, s.Height), true);
            for (int i = 0; i <= steps; i++) path.LineTo(new Point(s.Width * i / steps, s.Height * (level - height * (h[i] - 0.5))));
            path.LineTo(new Point(s.Width, s.Height));
            path.EndFigure(true);
        }
        c.DrawGeometry(Vertical((top, 0), (foot, 1)), null, g);
    }

    private static LinearGradientBrush Vertical(params (string Colour, double At)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative) };
        foreach (var (colour, at) in stops) b.GradientStops.Add(new GradientStop(Color.Parse(colour), at));
        return b;
    }
}

/// <summary>
/// Liquid Glass panel: refracts the blurred backdrop beneath it, layers a silky white frost tint,
/// diagonal glossy reflection, subtle elevation shadow, and a bright specular rim highlight.
/// </summary>
public sealed class Glass : Decorator
{
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<Glass, double>(nameof(Radius), 22);
    public static readonly StyledProperty<Color> TintProperty = AvaloniaProperty.Register<Glass, Color>(nameof(Tint), Color.Parse("#9EFFFFFF"));

    private static readonly IBrush Sheen = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.65, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#78FFFFFF"), 0),
            new GradientStop(Color.Parse("#22FFFFFF"), 0.38),
            new GradientStop(Color.Parse("#00FFFFFF"), 0.65),
            new GradientStop(Color.Parse("#1FFFFFFF"), 1)
        }
    };

    private static readonly IPen SpecularRim = new Pen(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#F5FFFFFF"), 0),
            new GradientStop(Color.Parse("#88FFFFFF"), 0.35),
            new GradientStop(Color.Parse("#55E8D6DC"), 0.72),
            new GradientStop(Color.Parse("#CCFFFFFF"), 1)
        }
    }, 1.25);

    private static readonly IPen SoftShadow = new Pen(new SolidColorBrush(Color.Parse("#143B222A")), 2);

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
        var inner = area.Deflate(0.6);
        var shadowRect = new Rect(inner.X, inner.Y + 2, inner.Width, inner.Height);
        context.DrawRectangle(null, SoftShadow, shadowRect, Radius, Radius);

        var clip = new RoundedRect(inner, Radius);
        using (context.PushClip(clip))
        {
            if (_sky?.Blurred is { } blurred)
                using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                    context.DrawImage(blurred, new Rect(blurred.Size), new Rect(_sky.Bounds.Size).Translate(-_origin));

            context.FillRectangle(new SolidColorBrush(Tint), inner);
            context.FillRectangle(Sheen, inner);
        }
        context.DrawRectangle(null, SpecularRim, inner, Radius, Radius);
    }
}
