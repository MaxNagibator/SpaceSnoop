using KeepShell.Diagnostics;
using SpaceSnoop.Core.Localization;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;

namespace SpaceSnoop.Wpf.Views.Diagnostics;

/// <summary>
/// Renders KeepShell's PerformanceChartData with live-localized axis labels,
/// threshold legend, time ticks, and hover tooltips.
/// </summary>
public sealed class LocalizedPerformanceChartCanvas : FrameworkElement
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data),
        typeof(PerformanceChartData),
        typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnDataChanged));

    public static readonly DependencyProperty DelayBrushProperty = DependencyProperty.Register(
        nameof(DelayBrush), typeof(Brush), typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MemoryBrushProperty = DependencyProperty.Register(
        nameof(MemoryBrush), typeof(Brush), typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(Brushes.MediumSeaGreen, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BandBrushProperty = DependencyProperty.Register(
        nameof(BandBrush), typeof(Brush), typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(Brushes.LightBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThresholdBrushProperty = DependencyProperty.Register(
        nameof(ThresholdBrush), typeof(Brush), typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(Brushes.OrangeRed, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BaselineBrushProperty = DependencyProperty.Register(
        nameof(BaselineBrush), typeof(Brush), typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LabelBrushProperty = DependencyProperty.Register(
        nameof(LabelBrush), typeof(Brush), typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SurfaceBrushProperty = DependencyProperty.Register(
        nameof(SurfaceBrush), typeof(Brush), typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(
        nameof(TextBrush), typeof(Brush), typeof(LocalizedPerformanceChartCanvas),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Typeface Sans = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private Point? _cursor;

    public PerformanceChartData? Data
    {
        get => (PerformanceChartData?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public Brush DelayBrush { get => (Brush)GetValue(DelayBrushProperty); set => SetValue(DelayBrushProperty, value); }

    public Brush MemoryBrush { get => (Brush)GetValue(MemoryBrushProperty); set => SetValue(MemoryBrushProperty, value); }

    public Brush BandBrush { get => (Brush)GetValue(BandBrushProperty); set => SetValue(BandBrushProperty, value); }

    public Brush ThresholdBrush { get => (Brush)GetValue(ThresholdBrushProperty); set => SetValue(ThresholdBrushProperty, value); }

    public Brush BaselineBrush { get => (Brush)GetValue(BaselineBrushProperty); set => SetValue(BaselineBrushProperty, value); }

    public Brush LabelBrush { get => (Brush)GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }

    public Brush SurfaceBrush { get => (Brush)GetValue(SurfaceBrushProperty); set => SetValue(SurfaceBrushProperty, value); }

    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    public LocalizedPerformanceChartCanvas()
    {
        LocalizationSource.Instance.SubscribeWeak(this, static c => c.InvalidateVisual());
    }

    private static void OnDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is LocalizedPerformanceChartCanvas canvas)
        {
            canvas.InvalidateVisual();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _cursor = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _cursor = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var dc = drawingContext;
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 40 || height < 40 || Data is not { HasData: true } data)
        {
            return;
        }

        const double padLeft = 10;
        const double padRight = 10;
        const double padTop = 8;
        const double bottomAxisHeight = 20;
        const double paneGap = 12;

        var plotX = padLeft;
        var plotW = Math.Max(10, width - padLeft - padRight);
        var usableH = Math.Max(20, height - padTop - bottomAxisHeight - paneGap);
        var topH = usableH * 0.56;
        var botH = usableH - topH;
        var topY = padTop;
        var botY = padTop + topH + paneGap;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        DrawBands(dc, data, plotX, topY, plotW, usableH + paneGap);
        DrawGridAndDelay(dc, data, plotX, topY, plotW, topH, dpi);
        DrawMemory(dc, data, plotX, botY, plotW, botH, dpi);
        DrawTimeAxis(dc, data, plotX, botY + botH + 2, plotW, dpi);

        if (_cursor is { } cursor && cursor.X >= plotX && cursor.X <= plotX + plotW)
        {
            DrawHover(dc, data, plotX, topY, plotW, botY + botH - topY, cursor.X, dpi);
        }
    }

    private void DrawBands(DrawingContext dc, PerformanceChartData data, double x, double y, double w, double h)
    {
        if (data.Bands.Count == 0)
        {
            return;
        }

        var brush = BandBrush.CloneCurrentValue();
        brush.Opacity = 0.25;
        brush.Freeze();
        foreach (var band in data.Bands)
        {
            var x0 = x + (Math.Clamp(band.Start, 0, 1) * w);
            var x1 = x + (Math.Clamp(band.End, 0, 1) * w);
            if (x1 > x0)
            {
                dc.DrawRectangle(brush, null, new Rect(x0, y, x1 - x0, h));
            }
        }
    }

    private void DrawGridAndDelay(DrawingContext dc, PerformanceChartData data, double x, double y, double w, double h, double dpi)
    {
        var basePen = new Pen(BaselineBrush, 1);
        basePen.Freeze();
        dc.DrawLine(basePen, new(x, y + h), new(x + w, y + h));

        foreach (var tick in data.DelayScale.Ticks)
        {
            var ty = y + (1 - Math.Clamp(tick.Offset, 0, 1)) * h;
            var gridPen = new Pen(BaselineBrush, 0.5) { Brush = BaselineBrush.CloneCurrentValue() };
            gridPen.Brush.Opacity = 0.35;
            gridPen.Freeze();
            dc.DrawLine(gridPen, new(x, ty), new(x + w, ty));
            DrawText(dc, tick.Label, x + 2, ty - 13, LabelBrush, dpi);
        }

        DrawText(dc, LocalizationSource.Instance.Get("Ui.Diag.Canvas.DelayAxis"), x + w - 80, y, LabelBrush, dpi, rightAlignWidth: 80);

        var thOffset = data.DelayScale.Offset(data.HitchThresholdMs);
        if (thOffset is > 0 and < 1)
        {
            var thY = y + (1 - thOffset) * h;
            var dash = new Pen(ThresholdBrush, 1) { DashStyle = DashStyles.Dash };
            dash.Freeze();
            dc.DrawLine(dash, new(x, thY), new(x + w, thY));
            var thText = LocalizationSource.Instance.Format("Ui.Diag.Canvas.Threshold", data.HitchThresholdMs);
            DrawText(dc, thText, x + 4, thY - 14, ThresholdBrush, dpi);
        }

        foreach (var segment in data.Delay)
        {
            DrawPolyline(dc, segment, DelayBrush, x, y, w, h);
        }

        if (data.ShowDots && data.Hitches.Count > 0)
        {
            foreach (var hitch in data.Hitches)
            {
                var px = x + hitch.X * w;
                var py = y + (1 - hitch.Y) * h;
                dc.DrawEllipse(ThresholdBrush, null, new(px, py), 3, 3);
            }
        }
    }

    private void DrawMemory(DrawingContext dc, PerformanceChartData data, double x, double y, double w, double h, double dpi)
    {
        var basePen = new Pen(BaselineBrush, 1);
        basePen.Freeze();
        dc.DrawLine(basePen, new(x, y + h), new(x + w, y + h));

        foreach (var tick in data.MemoryScale.Ticks)
        {
            var ty = y + (1 - Math.Clamp(tick.Offset, 0, 1)) * h;
            DrawText(dc, tick.Label, x + 2, ty - 13, LabelBrush, dpi);
        }

        DrawText(dc, LocalizationSource.Instance.Get("Ui.Diag.Canvas.MemoryAxis"), x + w - 160, y, LabelBrush, dpi, rightAlignWidth: 160);
        foreach (var segment in data.Memory)
        {
            DrawPolyline(dc, segment, MemoryBrush, x, y, w, h);
        }
    }

    private static void DrawPolyline(DrawingContext dc, IReadOnlyList<Point> points, Brush stroke, double x, double y, double w, double h)
    {
        if (points.Count < 2)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var first = new Point(x + points[0].X * w, y + (1 - points[0].Y) * h);
            ctx.BeginFigure(first, isFilled: false, isClosed: false);
            for (var i = 1; i < points.Count; i++)
            {
                ctx.LineTo(new(x + points[i].X * w, y + (1 - points[i].Y) * h), isStroked: true, isSmoothJoin: true);
            }
        }

        geometry.Freeze();
        var pen = new Pen(stroke, 1.75);
        pen.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private void DrawTimeAxis(DrawingContext dc, PerformanceChartData data, double x, double y, double w, double dpi)
    {
        foreach (var tick in data.TimeTicks)
        {
            var tx = x + (Math.Clamp(tick.Offset, 0, 1) * w);
            var label = FormatTickLabel(tick.Offset, data.SpanSeconds, tick.Label);
            DrawText(dc, label, tx, y, LabelBrush, dpi);
        }
    }

    private static string FormatTickLabel(double offset, double spanSeconds, string fallback)
    {
        if (offset >= 0.99)
        {
            return LocalizationSource.Instance.Get("Ui.Diag.Canvas.TickNow");
        }

        if (spanSeconds <= 0)
        {
            return fallback;
        }

        var secAgo = Math.Round((1 - Math.Clamp(offset, 0, 1)) * spanSeconds);
        if (secAgo <= 0)
        {
            return LocalizationSource.Instance.Get("Ui.Diag.Canvas.TickNow");
        }

        return secAgo >= 60 && secAgo % 60 == 0
            ? $"-{(secAgo / 60):N0} {LocalizationSource.Instance.Get("Ui.Diag.Canvas.MinutesUnit")}"
            : $"-{secAgo:N0} {LocalizationSource.Instance.Get("Ui.Diag.Canvas.SecondsUnit")}";
    }

    private void DrawHover(DrawingContext dc, PerformanceChartData data, double x, double y, double w, double h, double cursorX, double dpi)
    {
        if (data.Points.Count == 0)
        {
            return;
        }

        var rel = Math.Clamp((cursorX - x) / w, 0, 1);
        var nearest = data.Points.OrderBy(p => Math.Abs(p.Offset - rel)).First();
        var sx = x + nearest.Offset * w;

        var guidePen = new Pen(BaselineBrush, 1) { DashStyle = DashStyles.Dot };
        guidePen.Freeze();
        dc.DrawLine(guidePen, new(sx, y), new(sx, y + h));

        var delayLine = LocalizationSource.Instance.Format("Ui.Diag.Canvas.HoverDelay", nearest.UiDelayMs);
        var memLine = LocalizationSource.Instance.Format("Ui.Diag.Canvas.HoverMemory", SizeFormatter.Format(nearest.ManagedBytes));
        var text = string.IsNullOrWhiteSpace(nearest.Phase) ? $"{delayLine}\n{memLine}" : $"{delayLine}\n{memLine}\n{nearest.Phase}";

        var ft = new FormattedText(text, CoreLoc.CurrentCulture, FlowDirection.LeftToRight, Sans, 11, TextBrush, dpi);
        var boxW = ft.Width + 12;
        var boxH = ft.Height + 8;
        var boxX = sx + 10 + boxW > x + w ? sx - 10 - boxW : sx + 10;
        var boxY = y + 4;

        var borderPen = new Pen(BaselineBrush, 1);
        borderPen.Freeze();
        dc.DrawRoundedRectangle(SurfaceBrush, borderPen, new Rect(boxX, boxY, boxW, boxH), 4, 4);
        dc.DrawText(ft, new(boxX + 6, boxY + 4));
    }

    private static void DrawText(DrawingContext dc, string text, double x, double y, Brush brush, double dpi, double rightAlignWidth = 0)
    {
        var ft = new FormattedText(text, CoreLoc.CurrentCulture, FlowDirection.LeftToRight, Sans, 10.5, brush, dpi);
        if (rightAlignWidth > 0)
        {
            x = x + rightAlignWidth - ft.Width;
        }

        dc.DrawText(ft, new(x, y));
    }
}
