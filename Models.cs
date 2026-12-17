using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace YouShi;

public enum AppCategory
{
    Game = 0,
    Daily = 1
}

/// <summary>An app the user has chosen (or may choose) to include in the statistics.</summary>
public sealed class TrackedApp
{
    /// <summary>Lower-case executable file name, e.g. "petitplanet.exe". Stable across updates.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string ExePath { get; set; } = "";
    public AppCategory Category { get; set; } = AppCategory.Daily;
    public bool Enabled { get; set; } = true;
    public string Color { get; set; } = "#C8F36A";

    [JsonIgnore] public string ExeName => System.IO.Path.GetFileName(ExePath);
    [JsonIgnore] public string CategoryLabel => Category == AppCategory.Game ? Loc.T("游戏") : Loc.T("日用");
    [JsonIgnore] public bool FileExists => !string.IsNullOrWhiteSpace(ExePath) && System.IO.File.Exists(ExePath);
}

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public bool Paused { get; set; }
    public bool AutoStart { get; set; } = true;
    public List<TrackedApp> Apps { get; set; } = new();
    /// <summary>UI language: "zh-CN" (default) or "en-US".</summary>
    public string Language { get; set; } = Loc.Chinese;
}

public sealed class UsageDatabase
{
    public int Version { get; set; } = 1;
    /// <summary>Keyed by local date "yyyy-MM-dd".</summary>
    public Dictionary<string, DayUsage> Days { get; set; } = new();
}

public sealed class DayUsage
{
    /// <summary>Keyed by TrackedApp.Id.</summary>
    public Dictionary<string, AppDayUsage> Apps { get; set; } = new();

    /// <summary>
    /// Seconds the physical display was lit while recording was active, independent of how many
    /// tracked apps were open. Null means this day predates screen-on tracking (v1.0.1 or older).
    /// This is the only value used for the dashboard's headline duration; app durations are never
    /// added together to produce it.
    /// </summary>
    public double? ScreenOnSeconds { get; set; }

    /// <summary>Screen-on seconds per hour of the local day, 24 buckets.</summary>
    public double[] ScreenOnHourly { get; set; } = new double[24];
}

public sealed class AppDayUsage
{
    /// <summary>Seconds the app had at least one visible, titled, non-cloaked window.</summary>
    public double RunSeconds { get; set; }

    /// <summary>Seconds the app owned the foreground window.</summary>
    public double ForegroundSeconds { get; set; }

    /// <summary>Run seconds per hour of the local day, 24 buckets.</summary>
    public double[] Hourly { get; set; } = new double[24];
}

/// <summary>Friendly formatting shared by the dashboard, the chart tooltip and CSV.</summary>
public static class Formatting
{
    public static string DateKey(DateTime date) => date.ToString("yyyy-MM-dd");

    public static string FormatLong(double seconds)
    {
        long total = Math.Max(0, (long)Math.Floor(seconds));
        long h = total / 3600;
        long m = (total % 3600) / 60;
        long s = total % 60;
        if (Loc.IsEnglish)
        {
            if (h > 0) return m > 0 ? $"{h} h {m:00} min" : $"{h} h";
            if (m > 0) return $"{m} min {s:00} s";
            return $"{s} s";
        }
        if (h > 0) return m > 0 ? $"{h} 小时 {m:00} 分" : $"{h} 小时";
        if (m > 0) return $"{m} 分 {s:00} 秒";
        return $"{s} 秒";
    }

    public static string FormatCompact(double seconds)
    {
        long total = Math.Max(0, (long)Math.Floor(seconds));
        if (total <= 0) return Loc.T("0 分钟");
        if (total < 60) return Loc.IsEnglish ? $"{total} s" : $"{total} 秒";
        long h = total / 3600;
        long m = (total % 3600) / 60;
        if (Loc.IsEnglish)
        {
            if (h > 0) return m > 0 ? $"{h} h {m} min" : $"{h} h";
            return $"{m} min";
        }
        if (h > 0) return m > 0 ? $"{h} 小时 {m} 分" : $"{h} 小时";
        return $"{m} 分钟";
    }

    public static string FormatStat(double seconds)
    {
        long total = Math.Max(0, (long)Math.Floor(seconds));
        if (total <= 0) return Loc.T("0 分钟");
        long h = total / 3600;
        long m = (total % 3600) / 60;
        long s = total % 60;
        if (Loc.IsEnglish)
        {
            if (h > 0) return m > 0 ? $"{h} h {m:00} min" : $"{h} h";
            if (m > 0) return s > 0 ? $"{m} min {s:00} s" : $"{m} min";
            return $"{s} s";
        }
        if (h > 0) return m > 0 ? $"{h} 小时 {m:00} 分" : $"{h} 小时";
        if (m > 0) return s > 0 ? $"{m} 分 {s:00} 秒" : $"{m} 分钟";
        return $"{s} 秒";
    }

    /// <summary>Compact value for ranking columns, e.g. "2h 18m".</summary>
    public static string FormatRank(double seconds)
    {
        long total = Math.Max(0, (long)Math.Floor(seconds));
        if (total <= 0) return "0m";
        if (total < 60) return "<1m";
        long h = total / 3600;
        long m = (total % 3600) / 60;
        if (h > 0) return $"{h}h {m:00}m";
        return $"{m}m";
    }

    public static string FormatAxisHours(double hours)
    {
        if (hours <= 0) return "0";
        if (hours < 1) return Loc.IsEnglish ? $"{Math.Round(hours * 60):0}m" : $"{Math.Round(hours * 60):0}分";
        return Math.Abs(hours - Math.Round(hours)) < 0.001 ? $"{hours:0}h" : $"{hours:0.#}h";
    }

    public static string Weekday(DateTime date)
        => Loc.IsEnglish ? date.ToString("dddd", Loc.Culture) : "星期" + "日一二三四五六"[(int)date.DayOfWeek];

    public static string PeriodRangeText(PeriodType type, DateTime start, DateTime today)
    {
        if (Loc.IsEnglish)
        {
            if (type == PeriodType.Month) return start.ToString("MMMM yyyy", Loc.Culture);
            if (type == PeriodType.Week) return $"{start.ToString("MMM d", Loc.Culture)} – {start.AddDays(6).ToString("MMM d", Loc.Culture)}";
            return start.ToString("dddd, MMMM d, yyyy", Loc.Culture);
        }
        if (type == PeriodType.Month) return $"{start:yyyy年M月}";
        if (type == PeriodType.Week) return $"{start:M月d日} – {start.AddDays(6):M月d日}";
        return $"{start:yyyy年M月d日} · {Weekday(start)}";
    }
}

public enum PeriodType
{
    Day,
    Week,
    Month
}

/// <summary>Local calendar period helpers. Monday is the first day of a week.</summary>
public sealed class PeriodRange
{
    public PeriodType Type { get; init; }
    public DateTime Start { get; init; }
    public DateTime EndExclusive { get; init; }
    public DateTime PreviousStart { get; init; }
    public DateTime PreviousEndExclusive { get; init; }
    public DateTime Anchor { get; init; }

    public IEnumerable<DateTime> Dates()
    {
        for (var d = Start; d < EndExclusive; d = d.AddDays(1)) yield return d;
    }

    public static PeriodRange For(PeriodType type, DateTime anchor, DateTime today)
    {
        DateTime start;
        DateTime end;
        DateTime prevStart;
        DateTime prevEnd;
        if (type == PeriodType.Day)
        {
            start = anchor.Date;
            end = start.AddDays(1);
            prevStart = start.AddDays(-1);
            prevEnd = start;
        }
        else if (type == PeriodType.Week)
        {
            int diff = ((int)anchor.DayOfWeek + 6) % 7; // Monday = 0
            start = anchor.Date.AddDays(-diff);
            end = start.AddDays(7);
            prevStart = start.AddDays(-7);
            prevEnd = start;
        }
        else
        {
            start = new DateTime(anchor.Year, anchor.Month, 1);
            end = start.AddMonths(1);
            prevStart = start.AddMonths(-1);
            prevEnd = start;
        }
        return new PeriodRange
        {
            Type = type,
            Start = start,
            EndExclusive = end,
            PreviousStart = prevStart,
            PreviousEndExclusive = prevEnd,
            Anchor = anchor,
            Today = today.Date,
        };
    }

    /// <summary>Reference "today" used to clamp the current period to elapsed days only.</summary>
    public DateTime Today { get; private init; } = DateTime.Today;

    public PeriodRange WithToday(DateTime today)
    {
        return new PeriodRange
        {
            Type = Type, Start = Start, EndExclusive = EndExclusive,
            PreviousStart = PreviousStart, PreviousEndExclusive = PreviousEndExclusive,
            Anchor = Anchor, Today = today.Date,
        };
    }

    public bool IsCurrentPeriod => Today >= Start && Today < EndExclusive;
    public bool IsFuturePeriod => Start > Today;
    public int EffectiveDayCount
    {
        get
        {
            if (!IsCurrentPeriod) return (int)(EndExclusive - Start).TotalDays;
            return Math.Min((int)(EndExclusive - Start).TotalDays, (Today - Start).Days + 1);
        }
    }
}
