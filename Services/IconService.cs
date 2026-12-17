using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YouShi.Services;

/// <summary>Extracts and caches native app icons for the ranking / management lists.</summary>
public static class IconService
{
    private sealed record CachedIcon(string Stamp, ImageSource Source);
    private static readonly Dictionary<string, CachedIcon> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ImageSource?[] ByIdCache = new ImageSource?[1];

    public static ImageSource? GetIcon(TrackedApp app)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(app.ExePath) || !File.Exists(app.ExePath)) return null;
            var info = new FileInfo(app.ExePath);
            string stamp = info.Length + ":" + info.LastWriteTimeUtc.Ticks;
            if (Cache.TryGetValue(app.ExePath, out CachedIcon? cached) && cached.Stamp == stamp)
                return cached.Source;

            using Icon? icon = Icon.ExtractAssociatedIcon(app.ExePath);
            if (icon == null) return null;
            BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(64, 64));
            source.Freeze();
            Cache[app.ExePath] = new CachedIcon(stamp, source);
            return source;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>Small UI value helpers (frozen brushes, avatar initials).</summary>
public static class UiHelpers
{
    private static readonly Dictionary<string, SolidColorBrush> BrushCache = new(StringComparer.OrdinalIgnoreCase);

    public static SolidColorBrush BrushFromHex(string? hex, string fallback = "#C8F36A")
    {
        string key = string.IsNullOrWhiteSpace(hex) ? fallback : hex!;
        if (BrushCache.TryGetValue(key, out SolidColorBrush? cached)) return cached;
        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(key);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            BrushCache[key] = brush;
            return brush;
        }
        catch
        {
            if (!string.Equals(key, fallback, StringComparison.OrdinalIgnoreCase))
                return BrushFromHex(fallback, "#C8F36A");
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(200, 243, 106));
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>Translucent tint of an app colour, used behind icons and category chips.</summary>
    public static SolidColorBrush TintBrush(string? hex, byte alpha = 38, string fallback = "#C8F36A")
    {
        var baseBrush = BrushFromHex(hex, fallback);
        System.Windows.Media.Color color = baseBrush.Color;
        color.A = alpha;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static string Initial(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "·";
        string trimmed = name.Trim();
        return char.ToUpperInvariant(trimmed[0]).ToString();
    }
}
