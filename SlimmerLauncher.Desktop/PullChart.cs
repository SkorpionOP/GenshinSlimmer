using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SlimmerLauncher;

public sealed record MonthlyPullPoint(string Month, int Pulls, int FiveStars);

/// <summary>Warm, lightweight area chart showing pulls per month and 5★ pull markers.</summary>
public sealed class PullChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<MonthlyPullPoint>?> PointsProperty =
        AvaloniaProperty.Register<PullChart, IReadOnlyList<MonthlyPullPoint>?>(nameof(Points));

    private static readonly IBrush AreaFill = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#66FF5A7A"), 0),
            new GradientStop(Color.Parse("#10FF5A7A"), 1)
        }
    };
    private static readonly IPen LinePen = new Pen(new SolidColorBrush(Color.Parse("#FF7590")), 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#33FFFFFF")), 1);
    private static readonly IBrush GoldBrush = new SolidColorBrush(Color.Parse("#FFD479"));
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#E6DFF0"));

    static PullChart() => AffectsRender<PullChart>(PointsProperty);

    public IReadOnlyList<MonthlyPullPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public override void Render(DrawingContext c)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 40 || h <= 40) return;

        const double padLeft = 28, padRight = 10, padTop = 12, padBottom = 22;
        double cw = w - padLeft - padRight, ch = h - padTop - padBottom;
        var pts = Points ?? [];

        // Baseline & mid guide line
        c.DrawLine(GridPen, new Point(padLeft, padTop), new Point(w - padRight, padTop));
        c.DrawLine(GridPen, new Point(padLeft, padTop + ch / 2), new Point(w - padRight, padTop + ch / 2));
        c.DrawLine(GridPen, new Point(padLeft, padTop + ch), new Point(w - padRight, padTop + ch));

        if (pts.Count == 0)
        {
            var empty = new FormattedText("Sync wishes to see monthly pulls", System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, Typeface.Default, 12, LabelBrush);
            c.DrawText(empty, new Point(padLeft + (cw - empty.Width) / 2, padTop + (ch - empty.Height) / 2));
            return;
        }

        int maxPulls = Math.Max(pts.Max(p => p.Pulls), 10);
        // Round up to a friendly tick.
        int ceiling = ((maxPulls + 19) / 20) * 20;

        var maxLabel = new FormattedText(ceiling.ToString(), System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, Typeface.Default, 10, LabelBrush);
        c.DrawText(maxLabel, new Point(0, padTop - 6));

        var zeroLabel = new FormattedText("0", System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, Typeface.Default, 10, LabelBrush);
        c.DrawText(zeroLabel, new Point(padLeft - zeroLabel.Width - 6, padTop + ch - 7));

        Point[] coords = new Point[pts.Count];
        for (int i = 0; i < pts.Count; i++)
        {
            double x = pts.Count == 1 ? padLeft + cw / 2 : padLeft + cw * i / (pts.Count - 1);
            double y = padTop + ch * (1.0 - (double)pts[i].Pulls / ceiling);
            coords[i] = new Point(x, y);
        }

        if (coords.Length >= 2)
        {
            var fillGeo = new StreamGeometry();
            using (var ctx = fillGeo.Open())
            {
                ctx.BeginFigure(new Point(coords[0].X, padTop + ch), true);
                foreach (var p in coords) ctx.LineTo(p);
                ctx.LineTo(new Point(coords[^1].X, padTop + ch));
                ctx.EndFigure(true);
            }
            c.DrawGeometry(AreaFill, null, fillGeo);

            var lineGeo = new StreamGeometry();
            using (var ctx = lineGeo.Open())
            {
                ctx.BeginFigure(coords[0], false);
                for (int i = 1; i < coords.Length; i++) ctx.LineTo(coords[i]);
                ctx.EndFigure(false);
            }
            c.DrawGeometry(null, LinePen, lineGeo);
        }
        else
        {
            c.DrawRectangle(AreaFill, null, new Rect(coords[0].X - 16, coords[0].Y, 32, padTop + ch - coords[0].Y));
        }

        // Gold markers on months where a 5★ was pulled
        for (int i = 0; i < pts.Count; i++)
        {
            if (pts[i].FiveStars > 0)
                c.DrawEllipse(GoldBrush, null, coords[i], 3.5, 3.5);
        }

        // First & last month labels (plus middle if plenty of room)
        void DrawMonth(int index)
        {
            var ft = new FormattedText(pts[index].Month, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, Typeface.Default, 10, LabelBrush);
            double x = Math.Clamp(coords[index].X - ft.Width / 2, padLeft - 4, w - ft.Width);
            c.DrawText(ft, new Point(x, padTop + ch + 5));
        }
        DrawMonth(0);
        if (pts.Count > 2) DrawMonth(pts.Count / 2);
        if (pts.Count > 1) DrawMonth(pts.Count - 1);
    }
}
