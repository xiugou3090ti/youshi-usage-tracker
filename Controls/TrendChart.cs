using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using YouShi;
using YouShi.Services;

namespace YouShi.Controls;

public sealed class TrendSegment
{
    public string Name { get; init; } = "";
    public double Hours { get; init; }
    public Brush Brush { get; init; } = Brushes.Gray;
}

public sealed class TrendBucket
{
    public string AxisLabel { get; init; } = "";
    public string SubLabel { get; init; } = "";
    public string TooltipTitle { get; init; } = "";
    public List<TrendSegment> Segments { get; init; } = new();
    public double TotalHours => Segments.Sum(s => s.Hours);
}

/// <summary>
/// Stacked bar chart drawn directly with DrawingContext: rounded bars, 4 horizontal grid lines,
/// per-bucket hover highlight and a custom glass tooltip with a colour legend.
/// </summary>
public sealed class TrendChart : FrameworkElement
{
    private const double PadLeft = 46;
    private const double PadRight = 12;
    private const double PadTop = 10;
    private const double PadBottom = 42;

    private IReadOnlyList<TrendBucket> _buckets = Array.Empty<TrendBucket>();
    private int _hover = -1;
    private double _layoutSlot = 1;

    private static readonly Typeface Regular = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface Medium = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface Bold = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly SolidColorBrush TextBrush = Freeze("#F2F6FC");
    private static readonly SolidColorBrush SubLightBrush = Freeze("#C7D2E2");
    private static readonly SolidColorBrush AxisBrush = Freeze("#8A98AE");
    private static readonly SolidColorBrush AxisDimBrush = Freeze("#5D6B80");
    private static readonly SolidColorBrush ZeroBrush = Freeze("#263244");
    private static readonly SolidColorBrush HoverBrush = Freeze("#121C29");
    private static readonly SolidColorBrush TooltipBrush = Freeze("#0D141E");
    private static readonly SolidColorBrush TooltipBorderBrush = Freeze("#37485F");
    private static readonly SolidColorBrush SeparatorBrush = Freeze("#283548");
    private static readonly SolidColorBrush ShadowBrush = Freeze("#66000000");
    private static readonly Pen GridPen = FreezePen("#1C2633", 1);
    private static readonly Pen TooltipPen = FreezePen("#37485F", 1);
    private static readonly Pen SeparatorPen = FreezePen("#283548", 1);

    public TrendChart()
    {
        Focusable = false;
        ClipToBounds = false;
    }

    public void SetData(IReadOnlyList<TrendBucket> buckets)
    {
        _buckets = buckets ?? Array.Empty<TrendBucket>();
        // Keep an in-progress hover while live data refreshes every second; clear it only if invalid.
        if (_hover >= _buckets.Count) _hover = -1;
        InvalidateVisual();
    }

    private static SolidColorBrush Freeze(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static Pen FreezePen(string hex, double thickness)
    {
        var pen = new Pen(Freeze(hex), thickness);
        pen.Freeze();
        return pen;
    }

    private static FormattedText MakeText(string text, double size, Brush brush, Typeface face, double maxWidth = 0)
    {
        double dpi = 1.0;
        var ft = new FormattedText(text ?? "", Loc.Culture, FlowDirection.LeftToRight, face, size, brush, dpi);
        if (maxWidth > 0)
        {
            ft.MaxTextWidth = maxWidth;
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }
        return ft;
    }

    private static double NiceMax(double max)
    {
        if (max <= 0) return 1.0;
        double target = max * 1.05;
        double[] candidates = { 0.5, 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10, 12, 16, 20, 24, 32, 40, 48, 64, 80, 96, 120, 160, 200 };
        foreach (double c in candidates)
            if (c >= target) return c;
        return Math.Ceiling(target / 50.0) * 50.0;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 40 || h < 40) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        double plotW = Math.Max(10, w - PadLeft - PadRight);
        double plotH = Math.Max(10, h - PadTop - PadBottom);
        double bottom = PadTop + plotH;
        int n = _buckets.Count;
        _layoutSlot = n > 0 ? plotW / n : 1;

        double max = 0;
        foreach (TrendBucket b in _buckets) max = Math.Max(max, b.TotalHours);
        double yMax = NiceMax(max);

        // Horizontal grid lines and hour labels.
        for (int i = 0; i <= 4; i++)
        {
            double hours = yMax * i / 4.0;
            double y = Math.Round(bottom - plotH * i / 4.0) + 0.5;
            dc.DrawLine(GridPen, new Point(PadLeft, y), new Point(w - PadRight, y));
            FormattedText label = MakeText(Formatting.FormatAxisHours(hours), 11, AxisBrush, Regular);
            dc.DrawText(label, new Point(PadLeft - 10 - label.Width, y - label.Height / 2.0));
        }

        if (n == 0) return;

        double slot = plotW / n;
        double maxBar = n <= 2 ? 72 : n <= 7 ? 52 : n <= 12 ? 30 : Math.Min(24, Math.Max(5, slot * 0.64));
        double barW = Math.Max(2.5, Math.Min(maxBar, slot * 0.8));

        if (_hover >= 0 && _hover < n)
        {
            double hx = PadLeft + _hover * slot + 1;
            dc.DrawRoundedRectangle(HoverBrush, null, new Rect(hx, PadTop, Math.Max(1, slot - 2), plotH), 8, 8);
        }

        for (int i = 0; i < n; i++)
        {
            TrendBucket bucket = _buckets[i];
            double slotX = PadLeft + i * slot;
            double x = slotX + (slot - barW) / 2;
            double total = bucket.TotalHours;

            if (total <= 1e-9)
            {
                double emptyW = Math.Min(barW, 12);
                dc.DrawRoundedRectangle(ZeroBrush, null,
                    new Rect(slotX + (slot - emptyW) / 2, bottom - 4, emptyW, 4), 2, 2);
            }
            else
            {
                double totalH = Math.Max(1, total / yMax * plotH);
                double topY = Math.Min(bottom - 1, bottom - totalH);
                double radius = Math.Min(Math.Min(6, barW / 2), Math.Max(1, totalH / 2));
                var clip = new RectangleGeometry(new Rect(x, topY, barW, bottom - topY), radius, radius);
                clip.Freeze();
                dc.PushClip(clip);
                double cumulative = 0;
                foreach (TrendSegment segment in bucket.Segments)
                {
                    if (segment.Hours <= 1e-9) continue;
                    double segTop = bottom - (cumulative + segment.Hours) / yMax * plotH;
                    double segBottom = bottom - cumulative / yMax * plotH;
                    cumulative += segment.Hours;
                    double height = Math.Max(0.8, segBottom - segTop + 0.5);
                    dc.DrawRectangle(segment.Brush, null, new Rect(x, segTop, barW, height));
                }
                dc.Pop();
            }

            if (!string.IsNullOrEmpty(bucket.AxisLabel))
            {
                FormattedText label = MakeText(bucket.AxisLabel, 11, AxisBrush, Regular);
                dc.DrawText(label, new Point(slotX + (slot - label.Width) / 2, bottom + 9));
            }
            if (!string.IsNullOrEmpty(bucket.SubLabel))
            {
                FormattedText sub = MakeText(bucket.SubLabel, 10, AxisDimBrush, Regular);
                dc.DrawText(sub, new Point(slotX + (slot - sub.Width) / 2, bottom + 24));
            }
        }

        if (_hover >= 0 && _hover < n) DrawTooltip(dc, _buckets[_hover], w, h);
    }

#if DEBUG
    /// <summary>Development-only hook used by the layout snapshot tour.</summary>
    internal void DebugHighlightBusiest()
    {
        int best = -1;
        double max = 0;
        for (int i = 0; i < _buckets.Count; i++)
        {
            if (_buckets[i].TotalHours > max)
            {
                max = _buckets[i].TotalHours;
                best = i;
            }
        }
        _hover = best;
        InvalidateVisual();
    }

    internal void DebugClearHover()
    {
        _hover = -1;
        InvalidateVisual();
    }
#endif

    private void DrawTooltip(DrawingContext dc, TrendBucket bucket, double w, double h)
    {
        var segments = bucket.Segments.Where(s => s.Hours > 1e-9).OrderByDescending(s => s.Hours).ToList();
        var rows = new List<(Brush Brush, string Name, string Value)>();
        const int maxRows = 6;
        if (segments.Count > maxRows)
        {
            foreach (TrendSegment s in segments.Take(maxRows - 1))
                rows.Add((s.Brush, s.Name, Formatting.FormatCompact(s.Hours * 3600)));
            double otherHours = segments.Skip(maxRows - 1).Sum(s => s.Hours);
            rows.Add((UiHelpers.BrushFromHex("#5B6B82"), Loc.T("其他"), Formatting.FormatCompact(otherHours * 3600)));
        }
        else
        {
            foreach (TrendSegment s in segments)
                rows.Add((s.Brush, s.Name, Formatting.FormatCompact(s.Hours * 3600)));
        }

        string title = string.IsNullOrEmpty(bucket.TooltipTitle) ? Loc.T("亮屏时长") : bucket.TooltipTitle;
        string totalAmount = Formatting.FormatCompact(bucket.TotalHours * 3600);
        string totalText = Loc.IsEnglish ? "Total " + totalAmount : "共 " + totalAmount;
        FormattedText titleText = MakeText(title, 12.5, TextBrush, Bold, 250);
        FormattedText totalTextFormatted = MakeText(totalText, 11.5, SubLightBrush, Regular);

        double rowWidth = 0;
        var measuredRows = new List<(Brush Brush, FormattedText Name, FormattedText Value)>();
        foreach (var row in rows)
        {
            FormattedText name = MakeText(row.Name, 11.5, SubLightBrush, Regular, 158);
            FormattedText value = MakeText(row.Value, 11.5, TextBrush, Medium);
            measuredRows.Add((row.Brush, name, value));
            rowWidth = Math.Max(rowWidth, 8 + 8 + name.Width + 18 + value.Width);
        }

        double contentWidth = Math.Max(titleText.Width, Math.Max(totalTextFormatted.Width, rowWidth));
        double tw = Math.Max(178, Math.Min(300, contentWidth + 28));
        const double rowH = 20;
        double headerHeight = titleText.Height + 3 + totalTextFormatted.Height + 9 + 1 + 8;
        double th = 11 + headerHeight + measuredRows.Count * rowH + 8;

        double anchor = PadLeft + _hover * _layoutSlot + _layoutSlot / 2.0;
        double x = anchor + 16;
        if (x + tw > w - 4) x = anchor - tw - 16;
        if (x < 4) x = 4;
        if (x + tw > w - 4) x = Math.Max(4, w - 4 - tw);
        double y = PadTop + 8;
        if (y + th > h - 4) y = Math.Max(4, h - 4 - th);

        dc.DrawRoundedRectangle(ShadowBrush, null, new Rect(x + 2, y + 3, tw, th), 10, 10);
        dc.DrawRoundedRectangle(TooltipBrush, TooltipPen, new Rect(x, y, tw, th), 10, 10);

        double tx = x + 14, ty = y + 11;
        dc.DrawText(titleText, new Point(tx, ty));
        ty += titleText.Height + 3;
        dc.DrawText(totalTextFormatted, new Point(tx, ty));
        ty += totalTextFormatted.Height + 9;
        dc.DrawLine(SeparatorPen, new Point(tx, Math.Round(ty) + 0.5), new Point(x + tw - 14, Math.Round(ty) + 0.5));
        ty += 8;

        foreach (var row in measuredRows)
        {
            dc.DrawEllipse(row.Brush, null, new Point(tx + 4, ty + 10), 4, 4);
            dc.DrawText(row.Name, new Point(tx + 16, ty));
            dc.DrawText(row.Value, new Point(x + tw - 14 - row.Value.Width, ty));
            ty += rowH;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_buckets.Count == 0) return;
        Point p = e.GetPosition(this);
        int index = -1;
        if (p.X >= PadLeft && p.X <= ActualWidth - PadRight && p.Y >= 0 && p.Y <= ActualHeight)
            index = (int)Math.Floor((p.X - PadLeft) / Math.Max(1e-6, _layoutSlot));
        if (index < 0 || index >= _buckets.Count) index = -1;
        if (index != _hover)
        {
            _hover = index;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != -1)
        {
            _hover = -1;
            InvalidateVisual();
        }
    }
}
