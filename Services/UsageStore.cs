using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace YouShi.Services;

/// <summary>Owns settings.json / usage.json / app.log inside one data directory (local only).</summary>
public sealed class UsageStore
{
    public string DataDir { get; }
    public string SettingsPath => Path.Combine(DataDir, "settings.json");
    public string UsagePath => Path.Combine(DataDir, "usage.json");
    public string LogPath => Path.Combine(DataDir, "app.log");

    public AppSettings Settings { get; private set; } = new();
    public UsageDatabase Usage { get; private set; } = new();
    public bool IsFirstRun { get; private set; }
    public bool ReadOnlyTestData { get; private set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public UsageStore(string dataDir)
    {
        DataDir = Path.GetFullPath(dataDir);
    }

    public void Initialize()
    {
        Directory.CreateDirectory(DataDir);
        IsFirstRun = !File.Exists(SettingsPath);

        if (IsFirstRun)
        {
            Settings = AppDiscovery.CreateFreshSettings();
            SaveSettings();
            Log($"首次运行：建立应用库（{Settings.Apps.Count} 个候选，{Settings.Apps.Count(a => a.Enabled)} 个默认开启）。");
        }
        else
        {
            try
            {
                string json = File.ReadAllText(SettingsPath, Encoding.UTF8);
                Settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            catch (Exception ex)
            {
                string backup = SettingsPath + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                try { File.Copy(SettingsPath, backup, true); } catch { }
                Log("settings.json 无法读取，已备份并重建：" + ex.Message);
                Settings = AppDiscovery.CreateFreshSettings();
                SaveSettings();
            }
            NormalizeSettings();
        }

        try
        {
            if (File.Exists(UsagePath))
            {
                string json = File.ReadAllText(UsagePath, Encoding.UTF8);
                Usage = JsonSerializer.Deserialize<UsageDatabase>(json, JsonOptions) ?? new UsageDatabase();
            }
        }
        catch (Exception ex)
        {
            string backup = UsagePath + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try { File.Copy(UsagePath, backup, true); } catch { }
            Log("usage.json 无法读取，已备份为 " + backup + "：" + ex.Message);
            Usage = new UsageDatabase();
        }
        NormalizeUsage();
    }

    private void NormalizeSettings()
    {
        Settings.Apps ??= new List<TrackedApp>();
        Settings.Language = Loc.NormalizeLanguage(Settings.Language);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clean = new List<TrackedApp>();
        foreach (TrackedApp app in Settings.Apps)
        {
            if (app == null || string.IsNullOrWhiteSpace(app.ExePath)) continue;
            app.Id = AppDiscovery.NormalizeId(app.ExePath);
            if (!seen.Add(app.Id)) continue;
            if (string.IsNullOrWhiteSpace(app.Name)) app.Name = Path.GetFileNameWithoutExtension(app.ExePath);
            if (string.IsNullOrWhiteSpace(app.Color) || !app.Color.StartsWith("#")) app.Color = AppPalette.NextColor(clean);
            clean.Add(app);
        }
        Settings.Apps = clean;
    }

    private void NormalizeUsage()
    {
        Usage.Days ??= new Dictionary<string, DayUsage>();
        foreach (DayUsage day in Usage.Days.Values)
        {
            day.Apps ??= new Dictionary<string, AppDayUsage>();
            if (day.ScreenOnSeconds.HasValue &&
                (double.IsNaN(day.ScreenOnSeconds.Value) || double.IsInfinity(day.ScreenOnSeconds.Value) || day.ScreenOnSeconds.Value < 0))
                day.ScreenOnSeconds = 0;
            if (day.ScreenOnHourly == null || day.ScreenOnHourly.Length != 24)
            {
                var fixedHours = new double[24];
                if (day.ScreenOnHourly != null)
                    Array.Copy(day.ScreenOnHourly, fixedHours, Math.Min(24, day.ScreenOnHourly.Length));
                day.ScreenOnHourly = fixedHours;
            }
            for (int i = 0; i < 24; i++)
            {
                if (double.IsNaN(day.ScreenOnHourly[i]) || double.IsInfinity(day.ScreenOnHourly[i]) || day.ScreenOnHourly[i] < 0)
                    day.ScreenOnHourly[i] = 0;
            }
            foreach (AppDayUsage app in day.Apps.Values)
            {
                if (app.Hourly == null || app.Hourly.Length != 24)
                {
                    var fixedHours = new double[24];
                    if (app.Hourly != null)
                        Array.Copy(app.Hourly, fixedHours, Math.Min(24, app.Hourly.Length));
                    app.Hourly = fixedHours;
                }
                for (int i = 0; i < 24; i++)
                {
                    if (double.IsNaN(app.Hourly[i]) || double.IsInfinity(app.Hourly[i]) || app.Hourly[i] < 0) app.Hourly[i] = 0;
                }
                if (double.IsNaN(app.RunSeconds) || app.RunSeconds < 0) app.RunSeconds = 0;
                if (double.IsNaN(app.ForegroundSeconds) || app.ForegroundSeconds < 0) app.ForegroundSeconds = 0;
            }
        }
    }

    public DayUsage? FindDay(DateTime date)
    {
        return Usage.Days.TryGetValue(Formatting.DateKey(date), out DayUsage? day) ? day : null;
    }

    public DayUsage GetOrCreateDay(DateTime date)
    {
        string key = Formatting.DateKey(date);
        if (!Usage.Days.TryGetValue(key, out DayUsage? day))
        {
            day = new DayUsage();
            Usage.Days[key] = day;
        }
        return day;
    }

    public AppDayUsage GetOrCreateAppUsage(DateTime date, string appId)
    {
        DayUsage day = GetOrCreateDay(date);
        if (!day.Apps.TryGetValue(appId, out AppDayUsage? app))
        {
            app = new AppDayUsage();
            day.Apps[appId] = app;
        }
        return app;
    }

    public TrackedApp? FindApp(string id) => Settings.Apps.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));

    public bool SaveSettings()
    {
        return WriteAtomic(SettingsPath, JsonSerializer.Serialize(Settings, JsonOptions));
    }

    public void SaveUsage()
    {
        WriteAtomic(UsagePath, JsonSerializer.Serialize(Usage, JsonOptions));
    }

    private bool WriteAtomic(string path, string content)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            File.Move(tmp, path, true);
            return true;
        }
        catch (Exception ex)
        {
            Log($"写入 {Path.GetFileName(path)} 失败：{ex.Message}");
            return false;
        }
    }

    public void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var info = new FileInfo(LogPath);
            if (info.Exists && info.Length > 1024 * 1024)
            {
                string old = LogPath + ".old";
                try { File.Move(LogPath, old, true); } catch { }
            }
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}", new UTF8Encoding(false));
        }
        catch { /* logging must never crash tracking */ }
    }

    /// <summary>Exports every recorded app/day pair. UTF-8 BOM so Excel opens Chinese correctly.</summary>
    public void ExportCsv(string path)
    {
        var sb = new StringBuilder();
        sb.Append("日期,应用,分类,是否启用,运行时长(秒),运行时长(可读),前台时长(秒),前台时长(可读)").Append("\r\n");
        foreach (var dayPair in Usage.Days.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            foreach (var appPair in dayPair.Value.Apps.OrderByDescending(p => p.Value.RunSeconds))
            {
                if (appPair.Value.RunSeconds <= 0 && appPair.Value.ForegroundSeconds <= 0) continue;
                TrackedApp? app = FindApp(appPair.Key);
                string name = app?.Name ?? appPair.Key;
                string category = app == null ? "未知" : app.CategoryLabel;
                string enabled = app == null ? "否（已移除）" : (app.Enabled ? "是" : "否");
                string key = dayPair.Key;
                sb.Append(Csv(key)).Append(',')
                  .Append(Csv(name)).Append(',')
                  .Append(Csv(category)).Append(',')
                  .Append(Csv(enabled)).Append(',')
                  .Append(Math.Floor(appPair.Value.RunSeconds).ToString()).Append(',')
                  .Append(Csv(Formatting.FormatCompact(appPair.Value.RunSeconds))).Append(',')
                  .Append(Math.Floor(appPair.Value.ForegroundSeconds).ToString()).Append(',')
                  .Append(Csv(Formatting.FormatCompact(appPair.Value.ForegroundSeconds))).Append("\r\n");
            }
        }
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    private static string Csv(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }
}
