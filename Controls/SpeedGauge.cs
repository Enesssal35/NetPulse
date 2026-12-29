using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using NetPulse.Models;

namespace NetPulse.Controls;

public sealed class SpeedGauge : Control
{
    private static readonly double[] ScaleStops = [0, 10, 25, 50, 100, 250, 500, 1000];

    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<SpeedGauge, double>(nameof(Value), 0);

    public static readonly StyledProperty<TestPhase> PhaseProperty =
        AvaloniaProperty.Register<SpeedGauge, TestPhase>(nameof(Phase), TestPhase.Idle);

    public static readonly StyledProperty<string> SubtitleProperty =
        AvaloniaProperty.Register<SpeedGauge, string>(nameof(Subtitle), "Hazır");

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<SpeedGauge, double>(nameof(Progress), 0);

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public TestPhase Phase
    {
        get => GetValue(PhaseProperty);
        set => SetValue(PhaseProperty, value);
    }

    public string Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    static SpeedGauge()
    {
        AffectsRender<SpeedGauge>(ValueProperty, PhaseProperty, SubtitleProperty, ProgressProperty);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        double size = Math.Min(w, h);
        if (size <= 40) return;

        var center = new Point(w / 2.0, h / 2.0 + size * 0.08);
        double radius = size * 0.43;
        double stroke = Math.Max(6, size * 0.028);

        // 220° hassas yarım-yay kadran
        const double startDeg = 160.0;
        const double sweepDeg = 220.0;

        // İnce mat arka iz
        var trackPen = new Pen(new SolidColorBrush(Color.Parse("#27272A")), stroke, lineCap: PenLineCap.Round);
        DrawArc(context, center, radius, startDeg, sweepDeg, trackPen);

        // İnce ölçek çizgileri
        DrawTicks(context, center, radius - stroke - 8, startDeg, sweepDeg);

        // Değer yayı (düz, net, glow yok)
        double normalized = NormalizeSpeed(Value);
        double valueSweep = sweepDeg * normalized;
        if (valueSweep > 0.4)
        {
            var color = GetPhaseColor(Phase);
            var activePen = new Pen(new SolidColorBrush(color), stroke, lineCap: PenLineCap.Round);
            DrawArc(context, center, radius, startDeg, valueSweep, activePen);
        }

        // Dış ilerleme göstergesi (test sürerken çok ince)
        if (Phase is TestPhase.Ping or TestPhase.Download or TestPhase.Upload)
        {
            double progSweep = sweepDeg * Math.Clamp(Progress, 0, 1);
            if (progSweep > 0.4)
            {
                var progPen = new Pen(new SolidColorBrush(Color.Parse("#52525B")), 1.5, lineCap: PenLineCap.Round);
                DrawArc(context, center, radius + stroke + 6, startDeg, progSweep, progPen);
            }
        }

        // Merkez hız rakamı
        string speedText = Value >= 100 ? $"{Value:F0}" : $"{Value:F1}";
        var numTypeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        var numFt = new FormattedText(
            speedText,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            numTypeface,
            Math.Max(42, size * 0.22),
            new SolidColorBrush(Color.Parse("#F4F4F5")));

        context.DrawText(
            numFt,
            new Point(center.X - numFt.Width / 2.0, center.Y - numFt.Height * 0.60));

        // Birim ve durum
        var labelTypeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Normal);
        var unitFt = new FormattedText(
            "Mbps",
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            labelTypeface,
            Math.Max(13, size * 0.052),
            new SolidColorBrush(Color.Parse("#A1A1AA")));

        context.DrawText(
            unitFt,
            new Point(center.X - unitFt.Width / 2.0, center.Y + size * 0.08));

        var subFt = new FormattedText(
            Subtitle,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            labelTypeface,
            Math.Max(11.5, size * 0.044),
            new SolidColorBrush(GetSubtitleColor(Phase)));

        context.DrawText(
            subFt,
            new Point(center.X - subFt.Width / 2.0, center.Y + size * 0.19));
    }

    private static void DrawTicks(DrawingContext context, Point center, double r, double startDeg, double sweepDeg)
    {
        var tickPen = new Pen(new SolidColorBrush(Color.Parse("#3F3F46")), 1);
        var labelBrush = new SolidColorBrush(Color.Parse("#71717A"));
        var tf = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Normal);

        for (int i = 0; i < ScaleStops.Length; i++)
        {
            double frac = i / (double)(ScaleStops.Length - 1);
            double rad = DegToRad(startDeg + sweepDeg * frac);

            var p1 = new Point(center.X + Math.Cos(rad) * (r + 3), center.Y + Math.Sin(rad) * (r + 3));
            var p2 = new Point(center.X + Math.Cos(rad) * (r - 3), center.Y + Math.Sin(rad) * (r - 3));
            context.DrawLine(tickPen, p1, p2);

            string text = ScaleStops[i] >= 1000 ? "1G" : $"{ScaleStops[i]:F0}";
            var ft = new FormattedText(
                text,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                tf,
                10.5,
                labelBrush);

            var lp = new Point(
                center.X + Math.Cos(rad) * (r - 16) - ft.Width / 2.0,
                center.Y + Math.Sin(rad) * (r - 16) - ft.Height / 2.0);
            context.DrawText(ft, lp);
        }
    }

    private static double NormalizeSpeed(double mbps)
    {
        if (mbps <= 0) return 0;
        if (mbps >= ScaleStops[^1]) return 1;

        for (int i = 0; i < ScaleStops.Length - 1; i++)
        {
            double a = ScaleStops[i];
            double b = ScaleStops[i + 1];
            if (mbps >= a && mbps <= b)
                return (i + (mbps - a) / (b - a)) / (ScaleStops.Length - 1);
        }
        return 1;
    }

    private static void DrawArc(DrawingContext context, Point center, double radius, double startDeg, double sweepDeg, Pen pen)
    {
        if (sweepDeg <= 0.1) return;

        double startRad = DegToRad(startDeg);
        double endRad = DegToRad(startDeg + sweepDeg);

        var startPoint = new Point(center.X + Math.Cos(startRad) * radius, center.Y + Math.Sin(startRad) * radius);
        var endPoint = new Point(center.X + Math.Cos(endRad) * radius, center.Y + Math.Sin(endRad) * radius);

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(startPoint, false);
            ctx.ArcTo(endPoint, new Size(radius, radius), 0, sweepDeg > 180.0, SweepDirection.Clockwise);
        }

        context.DrawGeometry(null, pen, geo);
    }

    private static Color GetPhaseColor(TestPhase phase) => phase switch
    {
        TestPhase.Download => Color.Parse("#3B82F6"),
        TestPhase.Upload => Color.Parse("#22C55E"),
        TestPhase.Ping => Color.Parse("#EAB308"),
        TestPhase.Completed => Color.Parse("#3B82F6"),
        _ => Color.Parse("#52525B")
    };

    private static Color GetSubtitleColor(TestPhase phase) => phase switch
    {
        TestPhase.Download => Color.Parse("#60A5FA"),
        TestPhase.Upload => Color.Parse("#4ADE80"),
        TestPhase.Ping => Color.Parse("#FACC15"),
        TestPhase.Error => Color.Parse("#F87171"),
        _ => Color.Parse("#71717A")
    };

    private static double DegToRad(double deg) => deg * Math.PI / 180.0;
}
