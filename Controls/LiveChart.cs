using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace NetPulse.Controls;

public sealed class LiveChart : Control
{
    private readonly List<double> _downloadSamples = [];
    private readonly List<double> _uploadSamples = [];

    public void Reset()
    {
        _downloadSamples.Clear();
        _uploadSamples.Clear();
        InvalidateVisual();
    }

    public void AddDownloadSample(double mbps)
    {
        _downloadSamples.Add(Math.Max(0, mbps));
        InvalidateVisual();
    }

    public void AddUploadSample(double mbps)
    {
        _uploadSamples.Add(Math.Max(0, mbps));
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 60 || h < 40) return;

        const double padLeft = 2;
        const double padRight = 2;
        const double padTop = 8;
        const double padBottom = 6;

        double plotW = w - padLeft - padRight;
        double plotH = h - padTop - padBottom;

        // İnce yatay kılavuz çizgileri
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 113, 113, 122)), 1);
        for (int i = 0; i <= 2; i++)
        {
            double y = padTop + plotH * (i / 2.0);
            context.DrawLine(gridPen, new Point(padLeft, y), new Point(w - padRight, y));
        }

        double maxVal = 10;
        if (_downloadSamples.Count > 0) maxVal = Math.Max(maxVal, _downloadSamples.Max());
        if (_uploadSamples.Count > 0) maxVal = Math.Max(maxVal, _uploadSamples.Max());
        maxVal *= 1.15;

        if (_downloadSamples.Count == 0 && _uploadSamples.Count == 0)
        {
            var ft = new FormattedText(
                "Ölçüm grafiği",
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Normal),
                11.5,
                new SolidColorBrush(Color.Parse("#52525B")));
            context.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
            return;
        }

        DrawSeries(context, _downloadSamples, maxVal, padLeft, padTop, plotW, plotH, Color.Parse("#3B82F6"));
        DrawSeries(context, _uploadSamples, maxVal, padLeft, padTop, plotW, plotH, Color.Parse("#22C55E"));
    }

    private static void DrawSeries(
        DrawingContext context,
        List<double> samples,
        double maxVal,
        double padLeft,
        double padTop,
        double plotW,
        double plotH,
        Color color)
    {
        if (samples.Count < 2) return;

        int maxPoints = Math.Max(samples.Count, 24);
        double stepX = plotW / (maxPoints - 1);

        var lineGeo = new StreamGeometry();
        var fillGeo = new StreamGeometry();

        using (var lctx = lineGeo.Open())
        using (var fctx = fillGeo.Open())
        {
            double x0 = padLeft;
            double y0 = padTop + plotH - (samples[0] / maxVal) * plotH;

            lctx.BeginFigure(new Point(x0, y0), false);
            fctx.BeginFigure(new Point(x0, padTop + plotH), true);
            fctx.LineTo(new Point(x0, y0));

            for (int i = 1; i < samples.Count; i++)
            {
                double x = padLeft + i * stepX;
                double y = padTop + plotH - (samples[i] / maxVal) * plotH;
                lctx.LineTo(new Point(x, y));
                fctx.LineTo(new Point(x, y));
            }

            double lastX = padLeft + (samples.Count - 1) * stepX;
            fctx.LineTo(new Point(lastX, padTop + plotH));
            fctx.EndFigure(true);
        }

        var fillBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(40, color.R, color.G, color.B), 0),
                new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1)
            ]
        };

        context.DrawGeometry(fillBrush, null, fillGeo);
        context.DrawGeometry(null, new Pen(new SolidColorBrush(color), 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), lineGeo);
    }
}
