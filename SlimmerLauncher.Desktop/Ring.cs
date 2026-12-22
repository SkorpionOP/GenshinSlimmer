using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace SlimmerLauncher;

/// <summary>The storage ring: one arc per nation, sized by what it takes up. Sweeps in when its data changes.</summary>
public sealed class Ring : Control
{
    public static readonly StyledProperty<IReadOnlyList<Share>?> SharesProperty = AvaloniaProperty.Register<Ring, IReadOnlyList<Share>?>(nameof(Shares));
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<Ring, double>(nameof(Thickness), 14);

    private readonly Stopwatch _sweep = new();
    private int _hover = -1;

    static Ring() => AffectsRender<Ring>(SharesProperty, ThicknessProperty);

    public IReadOnlyList<Share>? Shares { get => GetValue(SharesProperty); set => SetValue(SharesProperty, value); }
    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    public event Action<Share?>? Hovered;

    public void Sweep()
    {
        _sweep.Restart();
        InvalidateVisual();
    }

    private double Radius => Math.Min(Bounds.Width, Bounds.Height) / 2 - Thickness / 2 - 7;

    public override void Render(DrawingContext c)
    {
        double r = Radius;
        if (r <= 0) return;
        var mid = new Point(Bounds.Width / 2, Bounds.Height / 2);
        c.DrawEllipse(Brushes.Transparent, null, mid, r + Thickness, r + Thickness);
        c.DrawEllipse(null, new Pen(new SolidColorBrush(Color.Parse("#38FFFFFF")), Thickness), mid, r, r);

        double t = _sweep.IsRunning ? Math.Min(_sweep.Elapsed.TotalSeconds / 1.0, 1) : 1;
        double grown = 1 - Math.Pow(1 - t, 3), at = 0;
        var shares = Shares ?? [];
        for (int i = 0; i < shares.Count; i++)
        {
            double size = shares[i].Fraction * grown, gap = shares.Count > 1 ? 0.004 : 0;
            if (size > gap * 2)
                using (c.PushOpacity(shares[i].Dim ? 0.25 : _hover >= 0 && _hover != i ? 0.45 : 1))
                    Arc(c, mid, r, at + gap, Math.Min(at + size - gap, 0.9999), shares[i].Brush, Thickness + (i == _hover ? 6 : 0));
            at += size;
        }
        if (t < 1) TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
        else _sweep.Reset();
    }

    private static void Arc(DrawingContext c, Point mid, double r, double from, double to, IBrush brush, double thickness)
    {
        Point At(double turn) => new(mid.X + r * Math.Sin(turn * Math.Tau), mid.Y - r * Math.Cos(turn * Math.Tau));
        var g = new StreamGeometry();
        using (var path = g.Open())
        {
            path.BeginFigure(At(from), false);
            path.ArcTo(At(to), new Size(r, r), 0, to - from > 0.5, SweepDirection.Clockwise);
            path.EndFigure(false);
        }
        c.DrawGeometry(null, new Pen(brush, thickness), g);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this) - new Point(Bounds.Width / 2, Bounds.Height / 2);
        double distance = Math.Sqrt(p.X * p.X + p.Y * p.Y), turn = (Math.Atan2(p.X, -p.Y) / Math.Tau + 1) % 1, at = 0;
        int found = -1;
        if (Math.Abs(distance - Radius) < Thickness * 1.6)
            for (int i = 0; i < (Shares?.Count ?? 0) && found < 0; i++)
                if ((at += Shares![i].Fraction) >= turn) found = i;
        SetHover(found);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHover(-1);
    }

    private void SetHover(int index)
    {
        if (index == _hover) return;
        _hover = index;
        Cursor = index >= 0 ? new Cursor(StandardCursorType.Hand) : null;
        Hovered?.Invoke(index >= 0 ? Shares![index] : null);
        InvalidateVisual();
    }
}

/// <summary>Soft golden petals &amp; motes drifting gently upward while the window is active.</summary>
public sealed class Embers : Control
{
    private readonly (double X, double Speed, double Size, double Phase, bool Gold)[] _sparks;
    private readonly Stopwatch _clock = new();

    public Embers()
    {
        var random = new Random(11);
        _sparks = Enumerable.Range(0, 28).Select(_ => (random.NextDouble(), 0.015 + random.NextDouble() * 0.03,
            1.1 + Math.Pow(random.NextDouble(), 2.6) * 2.5, random.NextDouble(), random.NextDouble() < 0.5)).ToArray();
    }

    public bool Running
    {
        get => _clock.IsRunning;
        set
        {
            if (value == _clock.IsRunning) return;
            if (value) _clock.Start(); else _clock.Stop();
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext c)
    {
        double now = _clock.Elapsed.TotalSeconds;
        foreach (var s in _sparks)
        {
            double life = (now * s.Speed + s.Phase) % 1;
            var p = new Point((s.X + Math.Sin(now * 0.45 + s.Phase * 18) * 0.014) * Bounds.Width, (1.02 - life * 0.96) * Bounds.Height);
            double light = Math.Sin(life * Math.PI) * 0.42;
            var colour = s.Gold ? Color.Parse("#C89340") : Color.Parse("#D96B7E");
            c.DrawEllipse(new SolidColorBrush(colour, light * 0.28), null, p, s.Size * 2.6, s.Size * 2.6);
            c.DrawEllipse(new SolidColorBrush(colour, light), null, p, s.Size, s.Size);
        }
        if (Running) TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
    }
}
