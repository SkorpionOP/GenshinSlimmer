using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace SlimmerLauncher;

/// <summary>The night scene behind the whole window. Also keeps a tiny copy of itself, which <see cref="Glass"/> stretches back up as its blur.</summary>
public sealed class Sky : Control
{
    private const double Shrink = 22; // one blurred pixel covers this many real ones
    private RenderTargetBitmap? _blurred;

    public static readonly StyledProperty<bool> MoonProperty = AvaloniaProperty.Register<Sky, bool>(nameof(Moon), true);

    static Sky() => AffectsRender<Sky>(MoonProperty);

    /// <summary>The moon shares its corner with page text, so only the Play page shows it.</summary>
    public bool Moon { get => GetValue(MoonProperty); set => SetValue(MoonProperty, value); }

    /// <summary>Raised after the scene changed size, so glass on top of it redraws.</summary>
    public event Action? Changed;

    public RenderTargetBitmap? Blurred => _blurred;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var size = e.NewSize;
        if (size.Width < 1 || size.Height < 1) return;
        var old = _blurred;
        var pixels = new PixelSize((int)Math.Ceiling(size.Width / Shrink), (int)Math.Ceiling(size.Height / Shrink));
        _blurred = new RenderTargetBitmap(pixels);
        using (var c = _blurred.CreateDrawingContext())
        using (c.PushTransform(Matrix.CreateScale(pixels.Width / size.Width, pixels.Height / size.Height)))
            Paint(c, size, false, false);
        old?.Dispose();
        Changed?.Invoke();
    }

    public override void Render(DrawingContext context) => Paint(context, Bounds.Size, true, Moon);

    private static void Paint(DrawingContext c, Size s, bool details, bool showMoon)
    {
        var all = new Rect(s);
        c.FillRectangle(Vertical(("#0B1130", 0), ("#1B2560", 0.42), ("#3F3B86", 0.68), ("#8A5C9E", 0.86), ("#D98F8F", 1)), all);

        // Aurora: wide soft lights in the logo's crystal blue, plus violet and jade.
        Glow(c, s, 0.16, 0.10, 0.52, 0.50, "#2E9FC4", 0.62);
        Glow(c, s, 0.52, 0.34, 0.46, 0.36, "#7A54D6", 0.58);
        Glow(c, s, 0.95, 0.62, 0.42, 0.44, "#33B7A0", 0.46);
        Glow(c, s, 0.05, 0.78, 0.36, 0.34, "#C25C93", 0.44);

        // Crescent moon behind the emblem.
        double r = 26;
        var moon = new Point(s.Width * 0.60, 116);
        if (showMoon) Glow(c, s, moon.X / s.Width, moon.Y / s.Height, 0.16, 0.22, "#F3D78E", 0.42);
        if (details)
        {
            if (showMoon)
            {
                var disc = new EllipseGeometry(new Rect(moon.X - r, moon.Y - r, r * 2, r * 2));
                var bite = new EllipseGeometry(new Rect(moon.X - r * 0.42, moon.Y - r * 1.22, r * 1.9, r * 1.9));
                c.DrawGeometry(Brush.Parse("#FBE9B8"), null, new CombinedGeometry(GeometryCombineMode.Exclude, disc, bite));
            }

            var random = new Random(28); // same sky every time
            for (int i = 0; i < 150; i++)
            {
                double x = random.NextDouble() * s.Width, y = Math.Pow(random.NextDouble(), 1.5) * s.Height * 0.72;
                double size = 0.5 + Math.Pow(random.NextDouble(), 5) * 1.5, light = 0.3 + random.NextDouble() * 0.6;
                var star = new SolidColorBrush(Colors.White, light);
                c.DrawEllipse(star, null, new Point(x, y), size, size);
                if (size < 1.5) continue;
                var ray = new Pen(new SolidColorBrush(Colors.White, light * 0.5), 0.8);
                c.DrawLine(ray, new Point(x - size * 4, y), new Point(x + size * 4, y));
                c.DrawLine(ray, new Point(x, y - size * 4), new Point(x, y + size * 4));
            }
        }

        // Peaks, far to near.
        Ridge(c, s, 0.80, 0.20, 5, "#5A4A8C", "#67508E");
        Ridge(c, s, 0.88, 0.17, 12, "#343069", "#3F3872");
        Ridge(c, s, 0.955, 0.12, 31, "#171C48", "#0E1233");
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

    /// <summary>A mountain skyline, roughened step by step from a few random heights. Fades into mist at its foot.</summary>
    private static void Ridge(DrawingContext c, Size s, double level, double height, int seed, string top, string foot)
    {
        var random = new Random(seed);
        const int steps = 256;
        var h = new double[steps + 1];
        for (int i = 0; i <= steps; i += 32) h[i] = random.NextDouble();
        for (int step = 32; step > 1; step /= 2)
            for (int i = step / 2; i < steps; i += step)
                h[i] = (h[i - step / 2] + h[i + step / 2]) / 2 + (random.NextDouble() - 0.5) * step / 52.0;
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

/// <summary>A frosted panel: shows the blurred <see cref="Sky"/> exactly where it covers it, under a tint and a lit edge.</summary>
public sealed class Glass : Decorator
{
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<Glass, double>(nameof(Radius), 18);
    public static readonly StyledProperty<Color> TintProperty = AvaloniaProperty.Register<Glass, Color>(nameof(Tint), Color.Parse("#70101A42"));

    private static readonly IBrush Sheen = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.35, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#2EFFFFFF"), 0), new GradientStop(Color.Parse("#0AFFFFFF"), 0.45), new GradientStop(Color.Parse("#00FFFFFF"), 1) }
    };
    private static readonly IPen Edge = new Pen(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#99FFFFFF"), 0), new GradientStop(Color.Parse("#26FFFFFF"), 0.4), new GradientStop(Color.Parse("#14FFFFFF"), 0.7), new GradientStop(Color.Parse("#59FFFFFF"), 1) }
    });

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

    // The blur must stay fixed to the window while the panel scrolls over it.
    private void FollowScroll(object? sender, EventArgs e)
    {
        if (_sky == null || this.TranslatePoint(default, _sky) is not { } p || p == _origin) return;
        _origin = p;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        var shape = new RoundedRect(area, Radius);
        using (context.PushClip(shape))
        {
            if (_sky?.Blurred is { } blurred)
                using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                    context.DrawImage(blurred, new Rect(blurred.Size), new Rect(_sky.Bounds.Size).Translate(-_origin));
            context.FillRectangle(new SolidColorBrush(Tint), area);
            context.FillRectangle(Sheen, area);
        }
        context.DrawRectangle(null, Edge, new RoundedRect(area.Deflate(0.5), Radius));
    }
}
