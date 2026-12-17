using System.Collections.Generic;

namespace YouShi.Services;

/// <summary>Palette used for app icons, chart segments, and leading accents.</summary>
public static class AppPalette
{
    public static readonly string[] Colors =
    {
        "#C8F36A", "#6EC8FF", "#FFB86B", "#FF84A1", "#B89AFF", "#5FE0C0", "#FFDF6B", "#7DA7FF",
        "#FF8C69", "#8FE388", "#E48BFF", "#57D2E8", "#F6D28A", "#9ED4A5", "#FF9E6D", "#8C9EFF",
    };

    public static string NextColor(IEnumerable<TrackedApp> apps, int salt = 0)
    {
        var used = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var app in apps) used.Add(app.Color);
        foreach (string color in Colors)
            if (!used.Contains(color)) return color;
        return Colors[(used.Count + salt) % Colors.Length];
    }
}
