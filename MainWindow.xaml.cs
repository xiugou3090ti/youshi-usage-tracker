using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using YouShi.Controls;
using YouShi.Services;

namespace YouShi;

public partial class MainWindow : Window
{
    private static readonly SolidColorBrush AccentBrush = UiHelpers.BrushFromHex("#C8F36A");
    private static readonly SolidColorBrush CyanBrush = UiHelpers.BrushFromHex("#63D7E6");
    private static readonly SolidColorBrush OrangeBrush = UiHelpers.BrushFromHex("#FF9D73");
    private static readonly SolidColorBrush MutedBrush = UiHelpers.BrushFromHex("#6C7B90");
    private static readonly SolidColorBrush SecondaryBrush = UiHelpers.BrushFromHex("#A8B6CA");
    private static readonly SolidColorBrush NeutralBadgeBrush = UiHelpers.BrushFromHex("#192533");
    private static readonly SolidColorBrush UpBadgeBrush = UiHelpers.BrushFromHex("#24361F");
    private static readonly SolidColorBrush DownBadgeBrush = UiHelpers.BrushFromHex("#38271F");
    private static readonly SolidColorBrush RemovedBrush = UiHelpers.BrushFromHex("#8A98AE");

    private readonly UsageStore _store;
    private TrackerService? _tracker;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _dateTimer;
    private UiTextRegistry _uiText = null!;

    private PeriodType _periodType = PeriodType.Day;
    private DateTime _anchor = DateTime.Today;
    private DateTime _lastToday = DateTime.Today;
    private string _view = "overview";
    private bool _isReady;
    private bool _allowClose;

    private string _appFilter = "all";
    private string? _pendingRemoveId;
    private double _championShare;

    private sealed class AppAggregate
    {
        public string Id { get; init; } = "";
        public TrackedApp? App { get; set; }
        public string Name { get; set; } = "";
        public string Color { get; set; } = "#C8F36A";
        public double RunSeconds { get; set; }
        public double ForegroundSeconds { get; set; }
        public int ActiveDays { get; set; }
        public double[] Hourly { get; } = new double[24];
    }

    public event Action? HiddenToTray;
    public event Action? AutoStartChanged;
    public event Action? LanguageChanged;

    public MainWindow(UsageStore store)
    {
        _store = store;
        InitializeComponent();
        _uiText = new UiTextRegistry(this);

        // The legend wraps if five long names do not fit on one row.
        LegendPanel.Height = double.NaN;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBorder.Visibility = Visibility.Collapsed;
        };

        _dateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _dateTimer.Tick += (_, _) => CheckDayRollover();
        _dateTimer.Start();

        SizeChanged += (_, _) =>
        {
            if (_isReady && _view == "overview") UpdateChampionShareWidth();
        };

        ApplyLanguageVisuals(false);
    }

    /// <summary>Called by App once the tracker exists (the window is constructed just before it).</summary>
    public void AttachTracker(TrackerService tracker)
    {
        if (_tracker != null) _tracker.Updated -= OnTrackerUpdated;
        _tracker = tracker;
        _tracker.Updated += OnTrackerUpdated;
        if (_isReady) UpdateTrackerIndicators();
    }

    public void TogglePause()
    {
        if (_tracker == null) return;
        _tracker.SetPaused(!_tracker.IsPaused);
        if (_isReady)
        {
            UpdateTrackerIndicators();
            if (_view == "overview") RefreshOverview();
        }
    }

    public void ToggleAutoStartFromTray()
    {
        ApplyAutoStart(!_store.Settings.AutoStart);
    }

    public void AllowClose()
    {
        _allowClose = true;
    }

    public void CloseForExit()
    {
        _allowClose = true;
        try
        {
            _toastTimer.Stop();
            _dateTimer.Stop();
            Close();
        }
        catch
        {
            // The application is already shutting down.
        }
    }

    public void ShowNotice(string message)
    {
        ShowToast(message);
    }

    // ------------------------------------------------------------------ language

    private void ApplyLanguageVisuals(bool refresh)
    {
        _uiText.Apply();
        SyncLanguageSelection();
        if (IsInitialized) Title = Loc.T("游时 — 你的时间账本");
        if (refresh && _isReady) ShowView();
    }

    private void SyncLanguageSelection()
    {
        bool english = Loc.Current == Loc.English;
        if (LanguageEnOption.IsChecked != english) LanguageEnOption.IsChecked = english;
        if (LanguageZhOption.IsChecked != !english) LanguageZhOption.IsChecked = !english;
    }

    private void LanguageOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag }) return;
        string wanted = Loc.NormalizeLanguage(tag);
        if (wanted == Loc.Current)
        {
            SyncLanguageSelection();
            return;
        }

        string previous = Loc.Current;
        Loc.Initialize(wanted);
        _store.Settings.Language = Loc.Current;
        bool saved = false;
        try { saved = _store.SaveSettings(); } catch { saved = false; }
        if (!saved)
        {
            // A failed write must not leave the interface claiming a preference was saved.
            Loc.Initialize(previous);
            _store.Settings.Language = Loc.Current;
            ApplyLanguageVisuals(true);
            ShowToast(Loc.T("未能保存设置，请检查存储目录的写入权限。"));
            return;
        }

        _toastTimer.Stop();
        ToastBorder.Visibility = Visibility.Collapsed;
        ApplyLanguageVisuals(true);
        LanguageChanged?.Invoke();
    }

    // ------------------------------------------------------------------ lifecycle

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_isReady)
        {
            _isReady = true;
            _anchor = DateTime.Today;
            _lastToday = DateTime.Today;
        }
        SyncAutoStartSwitch();
        ShowView();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        Hide();
        HiddenToTray?.Invoke();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (AddOverlay.Visibility == Visibility.Visible) { HideAddDialog(); e.Handled = true; }
            else if (ConfirmOverlay.Visibility == Visibility.Visible) { CloseConfirmDialog(); e.Handled = true; }
        }
        else if (e.Key == Key.Enter && AddOverlay.Visibility == Visibility.Visible)
        {
            TryAddApplication();
            e.Handled = true;
        }
    }

    private void CheckDayRollover()
    {
        if (!_isReady) return;
        DateTime today = DateTime.Today;
        if (today == _lastToday) return;

        bool wasCurrent = _view == "overview" && PeriodRange.For(_periodType, _anchor, _lastToday).IsCurrentPeriod;
        _lastToday = today;
        if (wasCurrent) _anchor = today;
        if (_view == "overview") RefreshOverview();
    }

    private void OnTrackerUpdated()
    {
        if (!_isReady) return;
        CheckDayRollover();
        UpdateTrackerIndicators();
        if (_view == "overview") RefreshOverview();
    }

    private void UpdateTrackerIndicators()
    {
        if (_tracker == null)
        {
            StatusDot.Fill = MutedBrush;
            StatusTitle.Text = Loc.T("准备中");
            StatusDetail.Text = Loc.T("正在初始化记录服务");
            PauseButton.Content = Loc.T("暂停记录");
            return;
        }

        if (_tracker.IsPaused)
        {
            StatusDot.Fill = OrangeBrush;
            StatusTitle.Text = Loc.T("已暂停");
            StatusDetail.Text = Loc.T("暂停期间不计入时长，点右上角可继续");
            PauseButton.Content = Loc.T("继续记录");
        }
        else if (_tracker.IsLocked)
        {
            StatusDot.Fill = MutedBrush;
            StatusTitle.Text = Loc.T("已锁定");
            StatusDetail.Text = Loc.T("锁屏或会话断开期间不会计时");
            PauseButton.Content = Loc.T("暂停记录");
        }
        else if (!_tracker.IsDisplayOn)
        {
            StatusDot.Fill = MutedBrush;
            StatusTitle.Text = Loc.T("屏幕已关闭");
            StatusDetail.Text = Loc.T("熄屏期间不计入亮屏时长或应用时长");
            PauseButton.Content = Loc.T("暂停记录");
        }
        else
        {
            StatusDot.Fill = AccentBrush;
            StatusTitle.Text = Loc.T("记录中");
            PauseButton.Content = Loc.T("暂停记录");
            if (!string.IsNullOrEmpty(_tracker.ForegroundId))
            {
                TrackedApp? app = _store.FindApp(_tracker.ForegroundId!);
                string name = app?.Name ?? _tracker.ForegroundId!;
                if (name.Length > 12) name = name.Substring(0, 11) + "…";
                StatusDetail.Text = Loc.F("正在使用：{0}", name);
            }
            else if (_tracker.RunningIds.Count > 0)
            {
                StatusDetail.Text = Loc.F("{0} 款已启用的应用正在运行", _tracker.RunningIds.Count);
            }
            else
            {
                StatusDetail.Text = Loc.T("后台待命中，仅统计已启用的应用");
            }
        }
    }

    // ------------------------------------------------------------------ navigation

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag }) return;
        if (tag == "apps" || tag == "settings")
        {
            _view = tag;
        }
        else
        {
            _view = "overview";
            _periodType = tag switch
            {
                "week" => PeriodType.Week,
                "month" => PeriodType.Month,
                _ => PeriodType.Day,
            };
            _anchor = DateTime.Today;
            _lastToday = DateTime.Today;
        }
        ShowView();
        MainScroll.ScrollToTop();
    }

    private void ShowView()
    {
        UpdateTrackerIndicators();
        OverviewPanel.Visibility = _view == "overview" ? Visibility.Visible : Visibility.Collapsed;
        AppsPanel.Visibility = _view == "apps" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = _view == "settings" ? Visibility.Visible : Visibility.Collapsed;

        if (_view == "apps")
        {
            PageTitle.Text = Loc.T("应用管理");
            PageSubtitle.Text = Loc.T("只记录你选择的应用：默认关闭的项目、系统窗口和其他软件都不会进入时长统计。");
            RefreshApps();
        }
        else if (_view == "settings")
        {
            PageTitle.Text = Loc.T("设置");
            PageSubtitle.Text = Loc.T("选择界面语言，重启后也会记住这一选择。");
            SyncLanguageSelection();
        }
        else
        {
            RefreshOverview();
        }
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        TogglePause();
    }

    private void PrevPeriodButton_Click(object sender, RoutedEventArgs e) => NavigatePeriod(-1);
    private void NextPeriodButton_Click(object sender, RoutedEventArgs e) => NavigatePeriod(1);

    private void TodayButton_Click(object sender, RoutedEventArgs e)
    {
        _anchor = DateTime.Today;
        _lastToday = DateTime.Today;
        if (_view == "overview") RefreshOverview();
    }

    private void NavigatePeriod(int direction)
    {
        DateTime today = DateTime.Today;
        PeriodRange range = PeriodRange.For(_periodType, _anchor, today);
        if (direction > 0)
        {
            if (range.IsCurrentPeriod) return;
            _anchor = _periodType switch
            {
                PeriodType.Day => range.Start.AddDays(1),
                PeriodType.Week => range.Start.AddDays(7),
                _ => range.Start.AddMonths(1),
            };
            if (_anchor > today) _anchor = today;
        }
        else
        {
            _anchor = _periodType switch
            {
                PeriodType.Day => range.Start.AddDays(-1),
                PeriodType.Week => range.Start.AddDays(-7),
                _ => range.Start.AddMonths(-1),
            };
        }
        RefreshOverview();
    }

    // ------------------------------------------------------------------ data aggregation

    private List<AppAggregate> AggregatePeriod(PeriodRange range, DateTime today)
    {
        var map = new Dictionary<string, AppAggregate>(StringComparer.OrdinalIgnoreCase);
        for (DateTime date = range.Start; date < range.EndExclusive && date <= today; date = date.AddDays(1))
        {
            DayUsage? day = _store.FindDay(date);
            if (day == null) continue;
            foreach (var pair in day.Apps)
            {
                AppDayUsage usage = pair.Value;
                if (usage.RunSeconds <= 0 && usage.ForegroundSeconds <= 0) continue;
                if (!map.TryGetValue(pair.Key, out AppAggregate? aggregate))
                {
                    aggregate = new AppAggregate { Id = pair.Key };
                    map[pair.Key] = aggregate;
                }
                aggregate.RunSeconds += Math.Max(0, usage.RunSeconds);
                aggregate.ForegroundSeconds += Math.Max(0, usage.ForegroundSeconds);
                aggregate.ActiveDays++;
                for (int hour = 0; hour < 24; hour++)
                {
                    double seconds = usage.Hourly != null && hour < usage.Hourly.Length ? usage.Hourly[hour] : 0;
                    if (seconds > 0) aggregate.Hourly[hour] += seconds;
                }
            }
        }

        var result = new List<AppAggregate>();
        foreach (AppAggregate aggregate in map.Values)
        {
            if (aggregate.RunSeconds <= 0.001) continue;
            aggregate.App = _store.FindApp(aggregate.Id);
            if (aggregate.App != null)
            {
                aggregate.Name = string.IsNullOrWhiteSpace(aggregate.App.Name) ? aggregate.Id : aggregate.App.Name;
                aggregate.Color = string.IsNullOrWhiteSpace(aggregate.App.Color) ? "#C8F36A" : aggregate.App.Color;
            }
            else
            {
                // History survives removal from the list; show it neutrally until the same exe is added again.
                aggregate.Name = aggregate.Id;
                aggregate.Color = "#8A98AE";
            }
            result.Add(aggregate);
        }

        return result
            .OrderByDescending(a => a.RunSeconds)
            .ThenByDescending(a => a.ForegroundSeconds)
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Adds the independently sampled display-on seconds. This is intentionally NOT a sum of
    /// app.RunSeconds: several tracked apps can be visible on the same lit screen at once.
    /// </summary>
    private double SumPeriodScreenOn(DateTime start, DateTime endExclusive, DateTime today)
    {
        double total = 0;
        for (DateTime date = start; date < endExclusive && date <= today; date = date.AddDays(1))
        {
            DayUsage? day = _store.FindDay(date);
            if (day?.ScreenOnSeconds is double seconds && seconds > 0) total += seconds;
        }
        return total;
    }

    private double[] SumPeriodScreenOnHourly(DateTime start, DateTime endExclusive, DateTime today)
    {
        var hourly = new double[24];
        for (DateTime date = start; date < endExclusive && date <= today; date = date.AddDays(1))
        {
            DayUsage? day = _store.FindDay(date);
            if (day?.ScreenOnHourly == null) continue;
            for (int h = 0; h < 24 && h < day.ScreenOnHourly.Length; h++)
                if (day.ScreenOnSeconds.HasValue && day.ScreenOnHourly[h] > 0)
                    hourly[h] += day.ScreenOnHourly[h];
        }
        return hourly;
    }

    private bool HasPeriodScreenOnHistory(DateTime start, DateTime endExclusive, DateTime today)
    {
        for (DateTime date = start; date < endExclusive && date <= today; date = date.AddDays(1))
        {
            if (_store.FindDay(date)?.ScreenOnSeconds.HasValue == true) return true;
        }
        return false;
    }

    private static string PeriodShortLabel(PeriodType type, PeriodRange range)
    {
        if (range.IsCurrentPeriod)
        {
            return type switch
            {
                PeriodType.Day => Loc.T("今日"),
                PeriodType.Week => Loc.T("本周"),
                _ => Loc.T("本月"),
            };
        }
        return type switch
        {
            PeriodType.Day => range.Start.ToString(Loc.IsEnglish ? "MMM d" : "M月d日", Loc.Culture),
            PeriodType.Week => Loc.IsEnglish
                ? $"{range.Start.ToString("MMM d", Loc.Culture)} – {range.Start.AddDays(6).ToString("MMM d", Loc.Culture)}"
                : $"{range.Start:M月d日}–{range.Start.AddDays(6):M月d日}",
            _ => range.Start.ToString(Loc.IsEnglish ? "MMMM yyyy" : "yyyy年M月", Loc.Culture),
        };
    }

    private static string DayCountLabel(int count) =>
        Loc.IsEnglish ? (count == 1 ? "1 day" : $"{count} days") : $"{count} 天";

    private static string AppCountLabel(int count) =>
        Loc.IsEnglish ? (count == 1 ? "1 app" : $"{count} apps") : $"{count} 款";

    private static string RecordedDaysLabel(int count) =>
        Loc.IsEnglish ? (count == 1 ? "Recorded on 1 day" : $"Recorded on {count} days") : $"有记录 {count} 天";

    // ------------------------------------------------------------------ overview rendering

    private void RefreshOverview()
    {
        if (!_isReady) return;

        DateTime today = DateTime.Today;
        _lastToday = today;
        PeriodRange range = PeriodRange.For(_periodType, _anchor, today);
        bool current = range.IsCurrentPeriod;

        PageTitle.Text = _periodType switch
        {
            PeriodType.Day => Loc.T(current ? "今日概览" : "按天统计"),
            PeriodType.Week => Loc.T(current ? "本周概览" : "按周统计"),
            _ => Loc.T(current ? "本月概览" : "按月统计"),
        };
        PageSubtitle.Text = _periodType switch
        {
            PeriodType.Day => Loc.T("亮屏总时长独立计时，同时看清每一款应用各自运行了多久。"),
            PeriodType.Week => Loc.T("以周为单位回看亮屏时长，也看清每款应用各自的运行时间。"),
            _ => Loc.T("以月为单位回看亮屏时长，也看清每款应用各自的运行时间。"),
        };

        PeriodRangeLabel.Text = Formatting.PeriodRangeText(_periodType, range.Start, today);
        PeriodRangeHint.Text = current
            ? _periodType switch
            {
                PeriodType.Day => Loc.T("今天 · 实时更新"),
                PeriodType.Week => Loc.IsEnglish
                    ? $"This week · {DayCountLabel(range.EffectiveDayCount)} elapsed"
                    : $"本周 · 已过 {range.EffectiveDayCount} 天",
                _ => Loc.IsEnglish
                    ? $"This month · {DayCountLabel(range.EffectiveDayCount)} elapsed"
                    : $"本月 · 已过 {range.EffectiveDayCount} 天",
            }
            : _periodType switch
            {
                PeriodType.Day => Loc.T("历史日期 · 已结算"),
                PeriodType.Week => Loc.T("历史周 · 共 7 天"),
                _ => Loc.F("历史月份 · 共 {0} 天", range.EffectiveDayCount),
            };
        NextPeriodButton.IsEnabled = !current;
        TodayButton.IsEnabled = !current;

        List<AppAggregate> aggregates = AggregatePeriod(range, today);
        // Headline total comes exclusively from independent display-power samples.
        double screenTotal = SumPeriodScreenOn(range.Start, range.EndExclusive, today);
        bool hasScreenHistory = HasPeriodScreenOnHistory(range.Start, range.EndExclusive, today);
        // For the still-running day/week/month, compare against the same elapsed share of the
        // previous period instead of its full length. Otherwise every early-week or early-month
        // view would look like a large drop simply because the current period is incomplete.
        DateTime comparisonEnd = range.PreviousEndExclusive;
        if (range.IsCurrentPeriod)
        {
            DateTime sameStageEnd = range.PreviousStart.AddDays(range.EffectiveDayCount);
            if (sameStageEnd < comparisonEnd) comparisonEnd = sameStageEnd;
        }
        double previousTotal = SumPeriodScreenOn(range.PreviousStart, comparisonEnd, today);

        // Comparison with the previous period.
        if (screenTotal < 1 && previousTotal < 1)
        {
            CompareText.Text = Loc.T("较上一周期 · 暂无对比");
            CompareText.Foreground = SecondaryBrush;
            CompareBadge.Background = NeutralBadgeBrush;
        }
        else if (previousTotal < 1)
        {
            CompareText.Text = Loc.T("较上一周期 · 新增记录");
            CompareText.Foreground = AccentBrush;
            CompareBadge.Background = UpBadgeBrush;
        }
        else
        {
            double delta = (screenTotal - previousTotal) / previousTotal * 100.0;
            if (Math.Abs(delta) < 0.05)
            {
                CompareText.Text = Loc.T("较上一周期 · 基本持平");
                CompareText.Foreground = SecondaryBrush;
                CompareBadge.Background = NeutralBadgeBrush;
            }
            else if (delta > 0)
            {
                CompareText.Text = Loc.IsEnglish
                    ? $"vs previous period  ↑ {delta:0.0}%"
                    : $"较上一周期  ↑ {delta:0.0}%";
                CompareText.Foreground = AccentBrush;
                CompareBadge.Background = UpBadgeBrush;
            }
            else
            {
                CompareText.Text = Loc.IsEnglish
                    ? $"vs previous period  ↓ {Math.Abs(delta):0.0}%"
                    : $"较上一周期  ↓ {Math.Abs(delta):0.0}%";
                CompareText.Foreground = OrangeBrush;
                CompareBadge.Background = DownBadgeBrush;
            }
        }

        HeroTotalText.Text = screenTotal > 0
            ? Formatting.FormatStat(screenTotal)
            : (!hasScreenHistory && aggregates.Count > 0 ? "—" : Loc.T("0 分钟"));
        bool legacyWithoutScreenData = !hasScreenHistory && aggregates.Count > 0;
        HeroSubText.Text = screenTotal > 0
            ? Loc.T("屏幕点亮才计时 · 与打开的应用数量无关")
            : legacyWithoutScreenData
                ? Loc.T("旧版记录不含亮屏时长，升级后开始累计")
                : _tracker?.IsPaused == true
                    ? Loc.T("亮屏计时已暂停，点右上角可继续")
                    : _tracker != null && !_tracker.IsDisplayOn
                        ? Loc.T("屏幕已关闭，亮屏后继续计时")
                        : Loc.T("屏幕点亮后自动累计 · 与打开的应用数量无关");
        HeroAppCountText.Text = aggregates.Count > 0
            ? Loc.IsEnglish ? $"{AppCountLabel(aggregates.Count)} with activity" : $"{aggregates.Count} 款应用有记录"
            : Loc.T("还没有应用记录");

        ChartTitleText.Text = _periodType switch
        {
            PeriodType.Day => Loc.T(current ? "今日 · 亮屏分布" : "当日 · 亮屏分布"),
            PeriodType.Week => Loc.T(current ? "本周 · 每日亮屏" : "当周 · 每日亮屏"),
            _ => Loc.T(current ? "本月 · 每日亮屏" : "当月 · 每日亮屏"),
        };

        UpdateLegend();
        OverviewChart.SetData(BuildTrendBuckets(range, today));

        // Shares use the original v1 style: each app's run time divided by the period's total
        // recorded run time. Unlike screen-on time, these shares form a 100% breakdown even when
        // several apps are running on the same lit screen. Bright-screen totals and trends stay
        // independent of app durations.
        double totalRunSeconds = aggregates.Sum(a => a.RunSeconds);
        double gameSeconds = aggregates.Where(a => a.App?.Category == AppCategory.Game).Sum(a => a.RunSeconds);
        double dailySeconds = Math.Max(0, totalRunSeconds - gameSeconds);
        CategoryDonut.SetSlices(new[]
        {
            new DonutSlice(gameSeconds, AccentBrush),
            new DonutSlice(dailySeconds, CyanBrush),
        });
        GameDonutText.Text = Formatting.FormatCompact(gameSeconds);
        DailyDonutText.Text = Formatting.FormatCompact(dailySeconds);
        if (totalRunSeconds <= 0)
        {
            DonutCenterValue.Text = "—";
            DonutCenterLabel.Text = Loc.T("暂无记录");
            DonutNote.Text = Loc.T("开始记录后显示分类占比");
        }
        else
        {
            double gamePct = gameSeconds / totalRunSeconds * 100.0;
            double dailyPct = dailySeconds / totalRunSeconds * 100.0;
            DonutCenterValue.Text = $"{Math.Round(gamePct):0}%";
            DonutCenterLabel.Text = Loc.T("游戏占比");
            DonutNote.Text = gameSeconds <= 0
                ? Loc.T("当前记录全部来自日用软件")
                : dailySeconds <= 0
                    ? Loc.T("当前记录全部来自游戏")
                    : Loc.IsEnglish
                        ? $"Games {gamePct:0}% · Daily {dailyPct:0}%"
                        : $"游戏 {gamePct:0}% · 日用 {dailyPct:0}%";
        }

        UpdateChampion(aggregates, totalRunSeconds, range);
        UpdateRanking(aggregates, totalRunSeconds, range);
        UpdateInsights(aggregates, screenTotal, hasScreenHistory, range, current, today);
    }

    private List<TrendBucket> BuildTrendBuckets(PeriodRange range, DateTime today)
    {
        var buckets = new List<TrendBucket>();

        if (_periodType == PeriodType.Day)
        {
            DayUsage? day = _store.FindDay(range.Start);
            for (int hour = 0; hour < 24; hour++)
            {
                var segments = new List<TrendSegment>();
                double seconds = day?.ScreenOnSeconds.HasValue == true
                                 && day.ScreenOnHourly != null && hour < day.ScreenOnHourly.Length
                    ? Math.Max(0, day.ScreenOnHourly[hour])
                    : 0;
                if (seconds > 1e-9)
                {
                    segments.Add(new TrendSegment
                    {
                        Name = Loc.T("亮屏"),
                        Hours = seconds / 3600.0,
                        Brush = AccentBrush,
                    });
                }
                buckets.Add(new TrendBucket
                {
                    AxisLabel = hour % 2 == 0 ? hour.ToString("00") : "",
                    TooltipTitle = $"{hour:00}:00 – {hour + 1:00}:00",
                    Segments = segments,
                });
            }
            return buckets;
        }

        for (DateTime date = range.Start; date < range.EndExclusive; date = date.AddDays(1))
        {
            if (range.IsCurrentPeriod && date > today) break;
            DayUsage? day = _store.FindDay(date);
            var segments = new List<TrendSegment>();
            double seconds = day?.ScreenOnSeconds is double value ? Math.Max(0, value) : 0;
            if (seconds > 1e-9)
            {
                segments.Add(new TrendSegment
                {
                    Name = Loc.T("亮屏"),
                    Hours = seconds / 3600.0,
                    Brush = AccentBrush,
                });
            }

            bool isToday = date.Date == today.Date;
            string weekdayShort = Loc.IsEnglish
                ? date.ToString("ddd", Loc.Culture)
                : "周" + "日一二三四五六"[(int)date.DayOfWeek];
            string title = Loc.IsEnglish
                ? $"{date.ToString("MMM d", Loc.Culture)} · {Formatting.Weekday(date)}" + (isToday ? " · " + Loc.T("今天") : "")
                : $"{date:M月d日} · {Formatting.Weekday(date)}" + (isToday ? " · 今天" : "");
            if (_periodType == PeriodType.Week)
            {
                buckets.Add(new TrendBucket
                {
                    AxisLabel = date.ToString("M/d"),
                    SubLabel = isToday ? Loc.T("今天") : weekdayShort,
                    TooltipTitle = title,
                    Segments = segments,
                });
            }
            else
            {
                buckets.Add(new TrendBucket
                {
                    AxisLabel = date.Day == 1 || date.Day % 5 == 0 ? date.Day.ToString() : "",
                    TooltipTitle = title,
                    Segments = segments,
                });
            }
        }
        return buckets;
    }

    private void UpdateLegend()
    {
        LegendPanel.Children.Clear();
        LegendPanel.Children.Add(CreateLegendItem(Loc.T("亮屏时长"), AccentBrush));
    }

    private static StackPanel CreateLegendItem(string name, Brush brush)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 13, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        panel.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = brush,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        panel.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 10.5,
            Foreground = SecondaryBrush,
            MaxWidth = 86,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });
        return panel;
    }

    private void UpdateChampion(List<AppAggregate> aggregates, double totalRunSeconds, PeriodRange range)
    {
        ChampionPeriodTag.Text = PeriodShortLabel(_periodType, range);
        if (aggregates.Count == 0)
        {
            _championShare = 0;
            ChampionName.Text = Loc.T("暂无记录");
            ChampionSub.Text = Loc.T("开始使用后显示最常运行的应用");
            ChampionCategory.Text = Loc.T("暂无");
            ChampionCategory.Foreground = SecondaryBrush;
            ChampionCategoryBadge.Background = NeutralBadgeBrush;
            ChampionInitial.Text = "—";
            ChampionInitial.Foreground = AccentBrush;
            ChampionIcon.Source = null;
            ChampionIconBg.Background = UiHelpers.BrushFromHex("#1B2634");
            ChampionShareText.Text = "";
            ChampionShareBar.Background = AccentBrush;
            UpdateChampionShareWidth();
            return;
        }

        AppAggregate top = aggregates[0];
        // Same share as the original version: the champion's run time as a percentage of the
        // period's total recorded app run time. The independent screen-on total is not involved.
        _championShare = totalRunSeconds > 0 ? Math.Min(1, Math.Max(0, top.RunSeconds / totalRunSeconds)) : 0;
        ChampionName.Text = top.Name;
        ChampionSub.Text = (top.App == null ? Loc.T("已移除的应用") : top.App.CategoryLabel) + " · " + RecordedDaysLabel(top.ActiveDays);
        ChampionInitial.Text = UiHelpers.Initial(top.Name);
        ChampionInitial.Foreground = UiHelpers.BrushFromHex(top.Color);
        ChampionIcon.Source = top.App != null ? IconService.GetIcon(top.App) : null;
        ChampionIconBg.Background = UiHelpers.TintBrush(top.Color, 38, "#8A98AE");

        if (top.App == null)
        {
            ChampionCategory.Text = Loc.T("已移除");
            ChampionCategory.Foreground = SecondaryBrush;
            ChampionCategoryBadge.Background = NeutralBadgeBrush;
        }
        else if (top.App.Category == AppCategory.Game)
        {
            ChampionCategory.Text = Loc.T("游戏");
            ChampionCategory.Foreground = AccentBrush;
            ChampionCategoryBadge.Background = UiHelpers.TintBrush("#C8F36A", 28);
        }
        else
        {
            ChampionCategory.Text = Loc.T("日用");
            ChampionCategory.Foreground = CyanBrush;
            ChampionCategoryBadge.Background = UiHelpers.TintBrush("#63D7E6", 28);
        }

        ChampionShareText.Text = Loc.IsEnglish
            ? $"of period total {_championShare * 100:0.0}%"
            : $"占本期 {_championShare * 100:0.0}%";
        ChampionShareBar.Background = UiHelpers.BrushFromHex(top.Color);
        UpdateChampionShareWidth();
    }

    private void UpdateChampionShareWidth()
    {
        double width = ChampionShareTrack.ActualWidth;
        if (width <= 0 || double.IsNaN(width)) width = 260;
        ChampionShareBar.Width = _championShare > 0 ? Math.Max(3, Math.Min(width, width * _championShare)) : 0;
    }

    private void UpdateRanking(List<AppAggregate> aggregates, double totalRunSeconds, PeriodRange range)
    {
        RankingCaption.Text = (Loc.IsEnglish ? "By runtime · " : "按运行时长 · ") + PeriodShortLabel(_periodType, range);
        RankingCountText.Text = AppCountLabel(aggregates.Count);
        EmptyState.Visibility = aggregates.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var rows = new List<RankingRow>();
        for (int i = 0; i < aggregates.Count; i++)
        {
            AppAggregate app = aggregates[i];
            // Original v1 share: this app's run time / all recorded apps' run time in the period.
            // The denominator is deliberately total app run time, not the independent screen-on time.
            double share = totalRunSeconds > 0 ? Math.Max(0, Math.Min(1, app.RunSeconds / totalRunSeconds)) : 0;
            bool removed = app.App == null;
            SolidColorBrush accent = UiHelpers.BrushFromHex(app.Color, "#8A98AE");
            SolidColorBrush categoryBrush = removed
                ? RemovedBrush
                : app.App!.Category == AppCategory.Game ? AccentBrush : CyanBrush;
            Brush categoryTint = removed
                ? NeutralBadgeBrush
                : UiHelpers.TintBrush(app.App!.Category == AppCategory.Game ? "#C8F36A" : "#63D7E6", 30);
            Brush iconBg = UiHelpers.TintBrush(app.Color, 36, "#8A98AE");
            Brush rankBrush = i switch
            {
                0 => AccentBrush,
                1 => UiHelpers.BrushFromHex("#DDE8F6"),
                2 => UiHelpers.BrushFromHex("#F4B56B"),
                _ => MutedBrush,
            };

            rows.Add(new RankingRow
            {
                Id = app.Id,
                RankText = (i + 1).ToString("00"),
                RankBrush = rankBrush,
                Name = app.Name,
                TimeText = Formatting.FormatCompact(app.RunSeconds),
                SubText = (Loc.IsEnglish ? "Foreground " : "前台活跃 ") + Formatting.FormatCompact(app.ForegroundSeconds),
                ShareText = Loc.IsEnglish ? $"Share {share * 100:0.0}%" : $"占比 {share * 100:0.0}%",
                BarWidth = share > 0 ? Math.Max(4, Math.Min(70, 70 * share)) : 0,
                CategoryLabel = removed ? Loc.T("已移除") : app.App!.CategoryLabel,
                AccentBrush = accent,
                CategoryBrush = categoryBrush,
                CategoryTint = categoryTint,
                IconBg = iconBg,
                Icon = app.App != null ? IconService.GetIcon(app.App) : null,
                Initial = UiHelpers.Initial(app.Name),
            });
        }
        RankingList.ItemsSource = rows;
    }

    private void UpdateInsights(List<AppAggregate> aggregates, double screenTotal, bool hasScreenHistory, PeriodRange range, bool current, DateTime today)
    {
        if (screenTotal > 0)
        {
            double[] hourly = SumPeriodScreenOnHourly(range.Start, range.EndExclusive, today);
            int bestHour = 0;
            for (int h = 1; h < 24; h++)
                if (hourly[h] > hourly[bestHour]) bestHour = h;
            if (hourly[bestHour] > 1e-9)
            {
                Insight1Value.Text = $"{bestHour:00}:00 – {bestHour + 1:00}:00";
                Insight1Note.Text = Loc.IsEnglish
                    ? $"Screen-on this hour · {Formatting.FormatCompact(hourly[bestHour])}"
                    : $"该时段亮屏 {Formatting.FormatCompact(hourly[bestHour])}";
            }
            else
            {
                Insight1Value.Text = Loc.T("暂无记录");
                Insight1Note.Text = Loc.T("亮屏分时数据积累后自动生成");
            }
            Insight2Value.Text = Formatting.FormatStat(screenTotal / Math.Max(1, range.EffectiveDayCount));
        }
        else
        {
            Insight1Value.Text = Loc.T("暂无记录");
            Insight1Note.Text = Loc.T("亮屏数据积累后自动生成");
            Insight2Value.Text = !hasScreenHistory && aggregates.Count > 0 ? Loc.T("暂无记录") : Loc.T("0 分钟");
        }

        if (aggregates.Count > 0)
        {
            int gameCount = aggregates.Count(a => a.App?.Category == AppCategory.Game);
            int dailyCount = aggregates.Count - gameCount;
            Insight3Value.Text = AppCountLabel(aggregates.Count);
            Insight3Note.Text = Loc.IsEnglish
                ? $"{(gameCount == 1 ? "1 game" : $"{gameCount} games")} · {(dailyCount == 1 ? "1 daily app" : $"{dailyCount} daily apps")}"
                : $"{gameCount} 款游戏 · {dailyCount} 款日用";
        }
        else
        {
            Insight3Value.Text = AppCountLabel(0);
            Insight3Note.Text = Loc.T("只统计已启用的应用");
        }

        int effectiveDays = Math.Max(1, range.EffectiveDayCount);
        Insight2Note.Text = current
            ? Loc.IsEnglish
                ? $"Average so far · {DayCountLabel(effectiveDays)}"
                : $"按已过去的 {effectiveDays} 个自然日计算"
            : Loc.IsEnglish
                ? $"Average over {DayCountLabel(effectiveDays)}"
                : $"按 {effectiveDays} 个自然日计算";
    }

    // ------------------------------------------------------------------ autostart

    private void SyncAutoStartSwitch()
    {
        bool on = _store.Settings.AutoStart;
        if (AutoStartSwitch.IsChecked != on) AutoStartSwitch.IsChecked = on;
    }

    private void AutoStartSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (!_isReady) return;
        ApplyAutoStart(AutoStartSwitch.IsChecked == true);
    }

    private void ApplyAutoStart(bool wanted)
    {
        bool usedStartupFolder = false;
        if (StartupService.IntegrationEnabled)
        {
            if (!StartupService.TrySetEnabled(wanted, out usedStartupFolder, out string error))
            {
                SyncAutoStartSwitch();
                if (IsVisible) ShowToast(Loc.T("设置开机自启动失败：") + error);
                else MessageBox.Show(Loc.T("设置开机自启动失败：") + "\n" + error, Loc.T("游时"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        _store.Settings.AutoStart = wanted;
        _store.SaveSettings();
        SyncAutoStartSwitch();
        AutoStartChanged?.Invoke();

        if (!StartupService.IntegrationEnabled)
            ShowToast(Loc.T(wanted ? "已保存开机自启动开关（测试模式未写入系统启动项）。" : "已关闭开机自启动开关（测试模式）。"));
        else if (wanted && usedStartupFolder)
            ShowToast(Loc.T("注册表启动项被系统限制，已改用“启动”文件夹设置开机自启。登录 Windows 后会在后台安静记录。"));
        else
            ShowToast(Loc.T(wanted ? "已开启开机自启动，登录 Windows 后会在后台安静记录。" : "已关闭开机自启动。"));
    }

    // ------------------------------------------------------------------ app manager

    private void AppFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isReady) return;
        _appFilter = FilterGame.IsChecked == true ? "game" : FilterDaily.IsChecked == true ? "daily" : "all";
        if (_view == "apps") RefreshApps();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isReady) return;
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (_view == "apps") RefreshApps();
    }

    private void UpdateAppsCount()
    {
        int total = _store.Settings.Apps.Count;
        int enabled = _store.Settings.Apps.Count(a => a.Enabled);
        AppsCountText.Text = Loc.IsEnglish ? $"{AppCountLabel(total)} · {enabled} enabled" : $"共 {total} 款 · 已启用 {enabled} 款";
    }

    private void RefreshApps()
    {
        if (!_isReady) return;
        string query = SearchBox.Text?.Trim() ?? "";
        var rows = new List<AppRow>();
        int index = 1;
        foreach (TrackedApp app in _store.Settings.Apps)
        {
            if (_appFilter == "game" && app.Category != AppCategory.Game) continue;
            if (_appFilter == "daily" && app.Category != AppCategory.Daily) continue;
            if (query.Length > 0 &&
                !app.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !app.ExeName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !app.ExePath.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;

            rows.Add(new AppRow(app, OnAppEnabledChanged) { IndexText = index.ToString("00") });
            index++;
        }

        AppsList.ItemsSource = rows;
        UpdateAppsCount();
        EmptyAppsText.Text = _store.Settings.Apps.Count == 0
            ? Loc.T("列表里还没有应用，点击“添加应用”或“扫描本机应用”开始。")
            : Loc.T("没有找到匹配的应用，试试别的关键词或筛选条件。");
        EmptyAppsText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAppEnabledChanged(AppRow row)
    {
        _store.SaveSettings();
        _tracker?.AfterAppsChanged();
        UpdateAppsCount();
        ShowToast(row.Enabled
            ? Loc.F("已启用「{0}」，后续运行时间会计入统计。", row.Name)
            : Loc.F("已暂停记录「{0}」，已有历史时长会保留。", row.Name));
    }

    private void ToggleCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AppRow row }) return;
        row.App.Category = row.App.Category == AppCategory.Game ? AppCategory.Daily : AppCategory.Game;
        _store.SaveSettings();
        RefreshApps();
        ShowToast(Loc.F("已将「{0}」切换为{1}。", row.Name, row.App.CategoryLabel));
    }

    private void DeleteApp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AppRow row }) return;
        _pendingRemoveId = row.App.Id;
        ConfirmTitleText.Text = Loc.F("移除「{0}」？", row.Name);
        ConfirmMessageText.Text = Loc.T("移除后不再记录这款应用，但已经保存的历史时长仍会保留。之后重新添加同一程序，就能恢复历史统计。");
        ConfirmOverlay.Visibility = Visibility.Visible;
    }

    private void ConfirmCancelButton_Click(object sender, RoutedEventArgs e) => CloseConfirmDialog();

    private void CloseConfirmDialog()
    {
        _pendingRemoveId = null;
        ConfirmOverlay.Visibility = Visibility.Collapsed;
    }

    private void ConfirmRemoveButton_Click(object sender, RoutedEventArgs e)
    {
        string? id = _pendingRemoveId;
        CloseConfirmDialog();
        if (string.IsNullOrEmpty(id)) return;
        TrackedApp? app = _store.FindApp(id!);
        if (app == null) return;
        _store.Settings.Apps.Remove(app);
        _store.SaveSettings();
        _tracker?.AfterAppsChanged();
        RefreshApps();
        ShowToast(Loc.F("已移除「{0}」，历史时长仍会保留。", app.Name));
    }

    private void ScanAppsButton_Click(object sender, RoutedEventArgs e)
    {
        Cursor previous = Mouse.OverrideCursor;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            int added = AppDiscovery.MergeDiscovered(_store.Settings);
            if (added > 0)
            {
                _store.SaveSettings();
                _tracker?.AfterAppsChanged();
            }
            RefreshApps();
            ShowToast(added > 0
                ? Loc.F("扫描完成，新发现 {0} 款应用，已加入列表（默认未启用）。", added)
                : Loc.T("扫描完成，没有发现新的应用。"));
        }
        catch (Exception ex)
        {
            ShowToast(Loc.T("扫描应用失败：") + ex.Message);
        }
        finally
        {
            Mouse.OverrideCursor = previous;
        }
    }

    // ------------------------------------------------------------------ add-app dialog

    private void AddAppButton_Click(object sender, RoutedEventArgs e)
    {
        AddNameBox.Text = "";
        AddPathBox.Text = "";
        AddErrorText.Text = "";
        AddErrorText.Visibility = Visibility.Collapsed;
        AddGameRadio.IsChecked = true;
        AddDailyRadio.IsChecked = false;
        AddOverlay.Visibility = Visibility.Visible;
        AddNameBox.Focus();
    }

    private void AddCancelButton_Click(object sender, RoutedEventArgs e) => HideAddDialog();

    private void HideAddDialog()
    {
        AddOverlay.Visibility = Visibility.Collapsed;
        AddErrorText.Visibility = Visibility.Collapsed;
    }

    private void BrowseExeButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("选择要记录的游戏或日用软件"),
            Filter = Loc.T("应用程序 (*.exe)|*.exe|所有文件 (*.*)|*.*"),
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true) return;

        string path = dialog.FileName;
        AddPathBox.Text = path;
        AddErrorText.Visibility = Visibility.Collapsed;
        if (string.IsNullOrWhiteSpace(AddNameBox.Text))
        {
            string friendly = AppDiscovery.GetFriendlyName(path);
            if (string.IsNullOrWhiteSpace(friendly)) friendly = Path.GetFileNameWithoutExtension(path);
            if (friendly.Length > 30) friendly = friendly.Substring(0, 30);
            AddNameBox.Text = friendly;
        }
        string guessName = string.IsNullOrWhiteSpace(AddNameBox.Text)
            ? Path.GetFileNameWithoutExtension(path)
            : AddNameBox.Text.Trim();
        bool isGame = AppDiscovery.GuessCategory(guessName, path) == AppCategory.Game;
        AddGameRadio.IsChecked = isGame;
        AddDailyRadio.IsChecked = !isGame;
    }

    private void ShowAddError(string message)
    {
        AddErrorText.Text = message;
        AddErrorText.Visibility = Visibility.Visible;
    }

    private void AddConfirmButton_Click(object sender, RoutedEventArgs e) => TryAddApplication();

    private void TryAddApplication()
    {
        string rawPath = (AddPathBox.Text ?? "").Trim().Trim('"').Trim();
        if (rawPath.Length == 0)
        {
            ShowAddError(Loc.T("请填写或浏览选择程序路径（.exe）。"));
            AddPathBox.Focus();
            return;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(rawPath));
        }
        catch
        {
            ShowAddError(Loc.T("路径格式不正确，请重新选择程序文件。"));
            AddPathBox.Focus();
            return;
        }
        if (!File.Exists(fullPath))
        {
            ShowAddError(Loc.T("找不到这个程序，请检查路径是否正确。"));
            AddPathBox.Focus();
            return;
        }
        if (!string.Equals(Path.GetExtension(fullPath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            ShowAddError(Loc.T("请选择 .exe 程序文件。"));
            AddPathBox.Focus();
            return;
        }

        string id = AppDiscovery.NormalizeId(fullPath);
        TrackedApp? existing = _store.Settings.Apps.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            ShowAddError(Loc.F("列表中已经有了「{0}」（同名程序只需添加一次）。", existing.Name));
            return;
        }

        string name = (AddNameBox.Text ?? "").Trim();
        if (name.Length == 0)
        {
            name = AppDiscovery.GetFriendlyName(fullPath);
            if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(fullPath);
            if (name.Length > 30) name = name.Substring(0, 30);
        }

        var app = new TrackedApp
        {
            Id = id,
            Name = name,
            ExePath = fullPath,
            Category = AddGameRadio.IsChecked == true ? AppCategory.Game : AppCategory.Daily,
            Enabled = true,
            Color = AppPalette.NextColor(_store.Settings.Apps),
        };
        _store.Settings.Apps.Add(app);
        _store.SaveSettings();
        _tracker?.AfterAppsChanged();
        HideAddDialog();
        RefreshApps();
        ShowToast(Loc.F("已添加「{0}」并开始记录。", app.Name));
    }

    // ------------------------------------------------------------------ toast

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBorder.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }
}
