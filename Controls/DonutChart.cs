using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace YouShi.Controls;

public sealed record DonutSlice(double Value, Brush Brush);

/// <summary>The concentric split ring in the hero card. Draws itself; no external chart library.</summary>
public sealed class DonutChart : FrameworkElement
{
    private IReadOnlyList<DonutSlice> _slices = Array.Empty<DonutSlice>();
    private readonly SolidColorBrush _baseBrush = new(Color.FromRgb(0x1D, 0x27, 0x35));

    public double RingThickness { get; set; } = 18;

    public DonutChart()
    {
        _baseBrush.Freeze();
        SnapsToDevicePixels = false;
    }

    public void SetSlices(IReadOnlyList<DonutSlice> slices)
    {
        _slices = slices;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 8 || h < 8) return;

        double thickness = Math.Max(4, Math.Min(RingThickness, Math.Min(w, h) / 4));
        double radius = (Math.Min(w, h) - thickness) / 2;
        var center = new Point(w / 2, h / 2);

        var basePen = new Pen(_baseBrush, thickness);
        basePen.Freeze();
        dc.DrawEllipse(null, basePen, center, radius, radius);

        double total = 0;
        var positive = new List<DonutSlice>();
        foreach (DonutSlice slice in _slices)
        {
            if (slice.Value > 0) { positive.Add(slice); total += slice.Value; }
        }
        if (total <= 1e-9 || radius <= 0) return;

        if (positive.Count == 1)
        {
            var singlePen = new Pen(positive[0].Brush, thickness);
            singlePen.Freeze();
            dc.DrawEllipse(null, singlePen, center, radius, radius);
            return;
        }

        double angle = -90.0;
        foreach (DonutSlice slice in positive)
        {
            double sweep = 360.0 * slice.Value / total;
            double gap = Math.Min(2.2, sweep * 0.22);
            double start = angle + gap / 2;
            double end = angle + sweep - gap / 2;
            if (end - start > 0.1)
            {
                Point p1 = PointOnCircle(center, radius, start);
                Point p2 = PointOnCircle(center, radius, end);
                var geometry = new StreamGeometry();
                using (StreamGeometryContext ctx = geometry.Open())
                {
                    ctx.BeginFigure(p1, false, false);
                    ctx.ArcTo(p2, new Size(radius, radius), 0, end - start > 180, SweepDirection.Clockwise, true, false);
                }
                geometry.Freeze();
                var pen = new Pen(slice.Brush, thickness);
                pen.Freeze();
                dc.DrawGeometry(null, pen, geometry);
            }
            angle += sweep;
        }
    }

    private static Point PointOnCircle(Point center, double radius, double degrees)
    {
        double rad = degrees * Math.PI / 180.0;
        return new Point(center.X + radius * Math.Cos(rad), center.Y + radius * Math.Sin(rad));
    }
}
