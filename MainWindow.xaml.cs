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

    public MainWindow(UsageStore store)
    {
        _store = store;
        InitializeComponent();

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
        UpdateTrackerIndicators();
        if (_view == "apps") RefreshApps(); else RefreshOverview();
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
            StatusTitle.Text = "准备中";
            StatusDetail.Text = "正在初始化记录服务";
            PauseButton.Content = "暂停记录";
            return;
        }

        if (_tracker.IsPaused)
        {
            StatusDot.Fill = OrangeBrush;
            StatusTitle.Text = "已暂停";
            StatusDetail.Text = "暂停期间不计入时长，点右上角可继续";
            PauseButton.Content = "继续记录";
        }
        else if (_tracker.IsLocked)
        {
            StatusDot.Fill = MutedBrush;
            StatusTitle.Text = "已锁定";
            StatusDetail.Text = "锁屏或会话断开期间不会计时";
            PauseButton.Content = "暂停记录";
        }
        else if (!_tracker.IsDisplayOn)
        {
            StatusDot.Fill = MutedBrush;
            StatusTitle.Text = "屏幕已关闭";
            StatusDetail.Text = "熄屏期间不计入亮屏时长或应用时长";
            PauseButton.Content = "暂停记录";
        }
        else
        {
            StatusDot.Fill = AccentBrush;
            StatusTitle.Text = "记录中";
            PauseButton.Content = "暂停记录";
            if (!string.IsNullOrEmpty(_tracker.ForegroundId))
            {
                TrackedApp? app = _store.FindApp(_tracker.ForegroundId!);
                string name = app?.Name ?? _tracker.ForegroundId!;
                if (name.Length > 12) name = name.Substring(0, 11) + "…";
                StatusDetail.Text = "正在使用：" + name;
            }
            else if (_tracker.RunningIds.Count > 0)
            {
                StatusDetail.Text = $"{_tracker.RunningIds.Count} 款已启用的应用正在运行";
            }
            else
            {
                StatusDetail.Text = "后台待命中，仅统计已启用的应用";
            }
        }
    }

    // ------------------------------------------------------------------ navigation

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag }) return;
        if (tag == "apps")
        {
            _view = "apps";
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
        if (_view == "apps")
        {
            OverviewPanel.Visibility = Visibility.Collapsed;
            AppsPanel.Visibility = Visibility.Visible;
            PageTitle.Text = "应用管理";
            PageSubtitle.Text = "只记录你选择的应用：默认关闭的项目、系统窗口和其他软件都不会进入时长统计。";
            UpdateTrackerIndicators();
            RefreshApps();
        }
        else
        {
            AppsPanel.Visibility = Visibility.Collapsed;
            OverviewPanel.Visibility = Visibility.Visible;
            UpdateTrackerIndicators();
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
                PeriodType.Day => "今日",
                PeriodType.Week => "本周",
                _ => "本月",
            };
        }
        return type switch
        {
            PeriodType.Day => range.Start.ToString("M月d日"),
            PeriodType.Week => $"{range.Start:M月d日}–{range.Start.AddDays(6):M月d日}",
            _ => range.Start.ToString("yyyy年M月"),
        };
    }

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
            PeriodType.Day => current ? "今日概览" : "按天统计",
            PeriodType.Week => current ? "本周概览" : "按周统计",
            _ => current ? "本月概览" : "按月统计",
        };
        PageSubtitle.Text = _periodType switch
        {
            PeriodType.Day => "亮屏总时长独立计时，同时看清每一款应用各自运行了多久。",
            PeriodType.Week => "以周为单位回看亮屏时长，也看清每款应用各自的运行时间。",
            _ => "以月为单位回看亮屏时长，也看清每款应用各自的运行时间。",
        };

        PeriodRangeLabel.Text = Formatting.PeriodRangeText(_periodType, range.Start, today);
        PeriodRangeHint.Text = current
            ? _periodType switch
            {
                PeriodType.Day => "今天 · 实时更新",
                PeriodType.Week => $"本周 · 已过 {range.EffectiveDayCount} 天",
                _ => $"本月 · 已过 {range.EffectiveDayCount} 天",
            }
            : _periodType switch
            {
                PeriodType.Day => "历史日期 · 已结算",
                PeriodType.Week => "历史周 · 共 7 天",
                _ => $"历史月份 · 共 {range.EffectiveDayCount} 天",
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
            CompareText.Text = "较上一周期 · 暂无对比";
            CompareText.Foreground = SecondaryBrush;
            CompareBadge.Background = NeutralBadgeBrush;
        }
        else if (previousTotal < 1)
        {
            CompareText.Text = "较上一周期 · 新增记录";
            CompareText.Foreground = AccentBrush;
            CompareBadge.Background = UpBadgeBrush;
        }
        else
        {
            double delta = (screenTotal - previousTotal) / previousTotal * 100.0;
            if (Math.Abs(delta) < 0.05)
            {
                CompareText.Text = "较上一周期 · 基本持平";
                CompareText.Foreground = SecondaryBrush;
                CompareBadge.Background = NeutralBadgeBrush;
            }
            else if (delta > 0)
            {
                CompareText.Text = $"较上一周期  ↑ {delta:0.0}%";
                CompareText.Foreground = AccentBrush;
                CompareBadge.Background = UpBadgeBrush;
            }
            else
            {
                CompareText.Text = $"较上一周期  ↓ {Math.Abs(delta):0.0}%";
                CompareText.Foreground = OrangeBrush;
                CompareBadge.Background = DownBadgeBrush;
            }
        }

        HeroTotalText.Text = screenTotal > 0
            ? Formatting.FormatStat(screenTotal)
            : (!hasScreenHistory && aggregates.Count > 0 ? "—" : "0 分钟");
        bool legacyWithoutScreenData = !hasScreenHistory && aggregates.Count > 0;
        HeroSubText.Text = screenTotal > 0
            ? "屏幕点亮才计时 · 与打开的应用数量无关"
            : legacyWithoutScreenData
                ? "旧版记录不含亮屏时长，升级后开始累计"
                : _tracker?.IsPaused == true
                    ? "亮屏计时已暂停，点右上角可继续"
                    : _tracker != null && !_tracker.IsDisplayOn
                        ? "屏幕已关闭，亮屏后继续计时"
                        : "屏幕点亮后自动累计 · 与打开的应用数量无关";
        HeroAppCountText.Text = aggregates.Count > 0 ? $"{aggregates.Count} 款应用有记录" : "还没有应用记录";

        ChartTitleText.Text = _periodType switch
        {
            PeriodType.Day => current ? "今日 · 亮屏分布" : "当日 · 亮屏分布",
            PeriodType.Week => current ? "本周 · 每日亮屏" : "当周 · 每日亮屏",
            _ => current ? "本月 · 每日亮屏" : "当月 · 每日亮屏",
        };

        UpdateLegend();
        OverviewChart.SetData(BuildTrendBuckets(range, today));

        // Category breakdown uses foreground-active time: only one app can own the foreground
        // at a time, unlike visible-window RunSeconds which may overlap across several apps.
        double gameSeconds = aggregates.Where(a => a.App?.Category == AppCategory.Game).Sum(a => a.ForegroundSeconds);
        double dailySeconds = aggregates.Where(a => a.App?.Category != AppCategory.Game).Sum(a => a.ForegroundSeconds);
        double foregroundActiveTotal = gameSeconds + dailySeconds;
        CategoryDonut.SetSlices(new[]
        {
            new DonutSlice(gameSeconds, AccentBrush),
            new DonutSlice(dailySeconds, CyanBrush),
        });
        GameDonutText.Text = Formatting.FormatCompact(gameSeconds);
        DailyDonutText.Text = Formatting.FormatCompact(dailySeconds);
        if (foregroundActiveTotal <= 0)
        {
            DonutCenterValue.Text = "—";
            DonutCenterLabel.Text = "暂无记录";
            DonutNote.Text = aggregates.Count > 0 ? "暂无可归属的前台活跃记录" : "开始记录后显示分类占比";
        }
        else
        {
            double gamePct = gameSeconds / foregroundActiveTotal * 100.0;
            double dailyPct = dailySeconds / foregroundActiveTotal * 100.0;
            DonutCenterValue.Text = $"{Math.Round(gamePct):0}%";
            DonutCenterLabel.Text = "游戏占比";
            DonutNote.Text = gameSeconds <= 0
                ? "前台活跃全部来自日用软件"
                : dailySeconds <= 0
                    ? "前台活跃全部来自游戏"
                    : $"游戏 {gamePct:0}% · 日用 {dailyPct:0}%";
        }

        UpdateChampion(aggregates, screenTotal, hasScreenHistory, range);
        UpdateRanking(aggregates, screenTotal, range);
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
                        Name = "亮屏",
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
                    Name = "亮屏",
                    Hours = seconds / 3600.0,
                    Brush = AccentBrush,
                });
            }

            string weekdayShort = "周" + "日一二三四五六"[(int)date.DayOfWeek];
            string title = $"{date:M月d日} · {Formatting.Weekday(date)}" + (date.Date == today.Date ? " · 今天" : "");
            if (_periodType == PeriodType.Week)
            {
                buckets.Add(new TrendBucket
                {
                    AxisLabel = date.ToString("M/d"),
                    SubLabel = date.Date == today.Date ? "今天" : weekdayShort,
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
        LegendPanel.Children.Add(CreateLegendItem("亮屏时长", AccentBrush));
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

    private void UpdateChampion(List<AppAggregate> aggregates, double screenTotal, bool hasScreenHistory, PeriodRange range)
    {
        ChampionPeriodTag.Text = PeriodShortLabel(_periodType, range);
        if (aggregates.Count == 0)
        {
            _championShare = 0;
            ChampionName.Text = "暂无记录";
            ChampionSub.Text = "开始使用后显示最常运行的应用";
            ChampionCategory.Text = "暂无";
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
        // A single app cannot run longer than the screen is lit. Use that independent total as
        // the denominator instead of adding all apps together.
        _championShare = screenTotal > 0 ? Math.Min(1, Math.Max(0, top.RunSeconds / screenTotal)) : 0;
        ChampionName.Text = top.Name;
        ChampionSub.Text = (top.App == null ? "已移除的应用" : top.App.CategoryLabel) + $" · 有记录 {top.ActiveDays} 天";
        ChampionInitial.Text = UiHelpers.Initial(top.Name);
        ChampionInitial.Foreground = UiHelpers.BrushFromHex(top.Color);
        ChampionIcon.Source = top.App != null ? IconService.GetIcon(top.App) : null;
        ChampionIconBg.Background = UiHelpers.TintBrush(top.Color, 38, "#8A98AE");

        if (top.App == null)
        {
            ChampionCategory.Text = "已移除";
            ChampionCategory.Foreground = SecondaryBrush;
            ChampionCategoryBadge.Background = NeutralBadgeBrush;
        }
        else if (top.App.Category == AppCategory.Game)
        {
            ChampionCategory.Text = "游戏";
            ChampionCategory.Foreground = AccentBrush;
            ChampionCategoryBadge.Background = UiHelpers.TintBrush("#C8F36A", 28);
        }
        else
        {
            ChampionCategory.Text = "日用";
            ChampionCategory.Foreground = CyanBrush;
            ChampionCategoryBadge.Background = UiHelpers.TintBrush("#63D7E6", 28);
        }

        ChampionShareText.Text = screenTotal > 0
            ? $"占亮屏 {_championShare * 100:0.0}%"
            : hasScreenHistory ? "占亮屏 0.0%" : "暂无亮屏数据";
        ChampionShareBar.Background = UiHelpers.BrushFromHex(top.Color);
        UpdateChampionShareWidth();
    }

    private void UpdateChampionShareWidth()
    {
        double width = ChampionShareTrack.ActualWidth;
        if (width <= 0 || double.IsNaN(width)) width = 260;
        ChampionShareBar.Width = _championShare > 0 ? Math.Max(3, Math.Min(width, width * _championShare)) : 0;
    }

    private void UpdateRanking(List<AppAggregate> aggregates, double screenTotal, PeriodRange range)
    {
        RankingCaption.Text = "按运行时长 · " + PeriodShortLabel(_periodType, range);
        RankingCountText.Text = $"{aggregates.Count} 款";
        EmptyState.Visibility = aggregates.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var rows = new List<RankingRow>();
        for (int i = 0; i < aggregates.Count; i++)
        {
            AppAggregate app = aggregates[i];
            // Shares describe how much of the period's screen-on time this app was running.
            // Different apps can overlap, so shares are deliberately not normalised to 100%.
            double share = screenTotal > 0 ? Math.Max(0, Math.Min(1, app.RunSeconds / screenTotal)) : 0;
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
                SubText = "前台活跃 " + Formatting.FormatCompact(app.ForegroundSeconds),
                ShareText = screenTotal > 0 ? $"占亮屏 {share * 100:0.0}%" : "暂无亮屏数据",
                BarWidth = share > 0 ? Math.Max(4, Math.Min(70, 70 * share)) : 0,
                CategoryLabel = removed ? "已移除" : app.App!.CategoryLabel,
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
                Insight1Note.Text = $"该时段亮屏 {Formatting.FormatCompact(hourly[bestHour])}";
            }
            else
            {
                Insight1Value.Text = "暂无记录";
                Insight1Note.Text = "亮屏分时数据积累后自动生成";
            }
            Insight2Value.Text = Formatting.FormatStat(screenTotal / Math.Max(1, range.EffectiveDayCount));
        }
        else
        {
            Insight1Value.Text = "暂无记录";
            Insight1Note.Text = "亮屏数据积累后自动生成";
            Insight2Value.Text = !hasScreenHistory && aggregates.Count > 0 ? "暂无记录" : "0 分钟";
        }

        if (aggregates.Count > 0)
        {
            int gameCount = aggregates.Count(a => a.App?.Category == AppCategory.Game);
            int dailyCount = aggregates.Count - gameCount;
            Insight3Value.Text = $"{aggregates.Count} 款";
            Insight3Note.Text = $"{gameCount} 款游戏 · {dailyCount} 款日用";
        }
        else
        {
            Insight3Value.Text = "0 款";
            Insight3Note.Text = "只统计已启用的应用";
        }

        int effectiveDays = Math.Max(1, range.EffectiveDayCount);
        Insight2Note.Text = current
            ? $"按已过去的 {effectiveDays} 个自然日计算"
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
                if (IsVisible) ShowToast("设置开机自启动失败：" + error);
                else MessageBox.Show("设置开机自启动失败：\n" + error, "游时", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        _store.Settings.AutoStart = wanted;
        _store.SaveSettings();
        SyncAutoStartSwitch();
        AutoStartChanged?.Invoke();

        if (!StartupService.IntegrationEnabled)
            ShowToast(wanted ? "已保存开机自启动开关（测试模式未写入系统启动项）。" : "已关闭开机自启动开关（测试模式）。");
        else if (wanted && usedStartupFolder)
            ShowToast("注册表启动项被系统限制，已改用“启动”文件夹设置开机自启。登录 Windows 后会在后台安静记录。");
        else
            ShowToast(wanted ? "已开启开机自启动，登录 Windows 后会在后台安静记录。" : "已关闭开机自启动。");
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
        AppsCountText.Text = $"共 {total} 款 · 已启用 {enabled} 款";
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
            ? "列表里还没有应用，点击“添加应用”或“扫描本机应用”开始。"
            : "没有找到匹配的应用，试试别的关键词或筛选条件。";
        EmptyAppsText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAppEnabledChanged(AppRow row)
    {
        _store.SaveSettings();
        _tracker?.AfterAppsChanged();
        UpdateAppsCount();
        ShowToast(row.Enabled
            ? $"已启用「{row.Name}」，后续运行时间会计入统计。"
            : $"已暂停记录「{row.Name}」，已有历史时长会保留。");
    }

    private void ToggleCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AppRow row }) return;
        row.App.Category = row.App.Category == AppCategory.Game ? AppCategory.Daily : AppCategory.Game;
        _store.SaveSettings();
        RefreshApps();
        ShowToast($"已将「{row.Name}」切换为{row.App.CategoryLabel}。");
    }

    private void DeleteApp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AppRow row }) return;
        _pendingRemoveId = row.App.Id;
        ConfirmTitleText.Text = $"移除「{row.Name}」？";
        ConfirmMessageText.Text = "移除后不再记录这款应用，但已经保存的历史时长仍会保留。之后重新添加同一程序，就能恢复历史统计。";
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
        ShowToast($"已移除「{app.Name}」，历史时长仍会保留。");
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
                ? $"扫描完成，新发现 {added} 款应用，已加入列表（默认未启用）。"
                : "扫描完成，没有发现新的应用。");
        }
        catch (Exception ex)
        {
            ShowToast("扫描应用失败：" + ex.Message);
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
            Title = "选择要记录的游戏或日用软件",
            Filter = "应用程序 (*.exe)|*.exe|所有文件 (*.*)|*.*",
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
            ShowAddError("请填写或浏览选择程序路径（.exe）。");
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
            ShowAddError("路径格式不正确，请重新选择程序文件。");
            AddPathBox.Focus();
            return;
        }
        if (!File.Exists(fullPath))
        {
            ShowAddError("找不到这个程序，请检查路径是否正确。");
            AddPathBox.Focus();
            return;
        }
        if (!string.Equals(Path.GetExtension(fullPath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            ShowAddError("请选择 .exe 程序文件。");
            AddPathBox.Focus();
            return;
        }

        string id = AppDiscovery.NormalizeId(fullPath);
        TrackedApp? existing = _store.Settings.Apps.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            ShowAddError($"列表中已经有了「{existing.Name}」（同名程序只需添加一次）。");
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
        ShowToast($"已添加「{app.Name}」并开始记录。");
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
