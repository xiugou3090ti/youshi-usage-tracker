#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace YouShi;

/// <summary>
/// Development-only visual QA. It renders the real window into PNG files without moving
/// the user's pointer or changing the foreground window. Compiled out of Release builds.
/// </summary>
public partial class MainWindow
{
    internal async Task RunSnapshotTourAsync(string snapshotDir)
    {
        string? previousDirectory = Environment.CurrentDirectory;
        try
        {
            Directory.CreateDirectory(snapshotDir);
            _snapshotDirectory = snapshotDir;
            File.WriteAllText(Path.Combine(snapshotDir, "qa.txt"), "游时 · 界面快照自检" + Environment.NewLine);

            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -20000;
            Top = 0;
            ShowInTaskbar = false;
            ShowActivated = false;
            Show();
            await SettleAsync();

            // 1. Today, top and lower part after a realistic scroll.
            Note("window", $"visible={IsVisible} state={WindowState} content={((FrameworkElement)Content).ActualWidth:0}x{((FrameworkElement)Content).ActualHeight:0}");
            await CaptureAsync(snapshotDir, "01-today");
            LogOverviewValues();
            MainScroll.ScrollToVerticalOffset(410);
            await SettleAsync();
            await CaptureAsync(snapshotDir, "02-today-ranking");

            // 2. Chart hover with the richest bucket selected.
            MainScroll.ScrollToTop();
            await SettleAsync();
            OverviewChart.DebugHighlightBusiest();
            await SettleAsync();
            await CaptureAsync(snapshotDir, "03-today-tooltip");
            OverviewChart.DebugClearHover();

            // 3. Week view, top + ranking.
            await SelectPeriodAsync(PeriodType.Week, DateTime.Today, NavWeek, "04-week");
            MainScroll.ScrollToVerticalOffset(410);
            await SettleAsync();
            await CaptureAsync(snapshotDir, "05-week-ranking");

            // 4. This month, previous month, previous week.
            await SelectPeriodAsync(PeriodType.Month, DateTime.Today, NavMonth, "06-month");
            DateTime previousMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1);
            await SelectPeriodAsync(PeriodType.Month, previousMonth, NavMonth, "07-previous-month");
            MainScroll.ScrollToVerticalOffset(360);
            await SettleAsync();
            await CaptureAsync(_snapshotDirectory, "07-previous-month-ranking");
            await SelectPeriodAsync(PeriodType.Week, DateTime.Today.AddDays(-7), NavWeek, "08-previous-week");

            // 5. Day with no data, checking the empty-state copy and layout.
            await SelectPeriodAsync(PeriodType.Day, DateTime.Today.AddDays(-400), NavDay, "09-day-empty");

            // 6. App manager, scrolled list, filtered list, search with no matches.
            _view = "apps";
            _anchor = DateTime.Today;
            NavApps.IsChecked = true;
            MainScroll.ScrollToTop();
            ShowView();
            await SettleAsync();
            await CaptureAsync(snapshotDir, "10-apps");
            MainScroll.ScrollToVerticalOffset(MainScroll.ScrollableHeight);
            await SettleAsync();
            await CaptureAsync(snapshotDir, "11-apps-scrolled");

            MainScroll.ScrollToTop();
            FilterGame.IsChecked = true;
            await SettleAsync();
            await CaptureAsync(snapshotDir, "12-apps-games");
            FilterGame.IsChecked = false;
            FilterAll.IsChecked = true;

            SearchBox.Text = "没有这个软件xyz";
            await SettleAsync();
            await CaptureAsync(snapshotDir, "13-apps-search-empty");
            SearchBox.Text = "";
            await SettleAsync();

            // 7. Both dialogs. Neither confirmation nor removal is actually committed.
            AddAppButton_Click(this, new RoutedEventArgs());
            await SettleAsync();
            await CaptureAsync(snapshotDir, "14-add-dialog");
            HideAddDialog();
            await SettleAsync();

            if (AppsList.ItemsSource is IEnumerable<AppRow> rows)
            {
                AppRow? first = rows.FirstOrDefault();
                if (first != null)
                {
                    DeleteApp_Click(new Button { DataContext = first }, new RoutedEventArgs());
                    await SettleAsync();
                    await CaptureAsync(snapshotDir, "15-remove-dialog");
                    CloseConfirmDialog();
                    await SettleAsync();
                }
            }

            // 8. Paused visual state. Restore the persisted flag at the end.
            bool wasPaused = _tracker?.IsPaused == true;
            _view = "overview";
            _periodType = PeriodType.Day;
            _anchor = DateTime.Today;
            NavDay.IsChecked = true;
            MainScroll.ScrollToTop();
            if (_tracker != null && !wasPaused) _tracker.SetPaused(true);
            ShowView();
            await SettleAsync();
            await CaptureAsync(snapshotDir, "16-paused");
            if (_tracker != null && !wasPaused) _tracker.SetPaused(false);
            await SettleAsync();

            Note("tour", "completed");
        }
        finally
        {
            Environment.CurrentDirectory = previousDirectory ?? "";
        }
    }

    private async Task SelectPeriodAsync(PeriodType type, DateTime anchor, RadioButton nav, string fileName, double scroll = 0)
    {
        _view = "overview";
        _periodType = type;
        _anchor = anchor;
        _lastToday = DateTime.Today;
        nav.IsChecked = true;
        MainScroll.ScrollToTop();
        ShowView();
        await SettleAsync();
        if (scroll > 0)
        {
            MainScroll.ScrollToVerticalOffset(scroll);
            await SettleAsync();
        }
        await CaptureAsync(_snapshotDirectory!, fileName);
    }

    private string? _snapshotDirectory;

    private async Task SettleAsync()
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(120);
        UpdateLayout();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
    }

    private async Task CaptureAsync(string directory, string name)
    {
        _snapshotDirectory = directory;
        UpdateLayout();
        if (Content is not FrameworkElement root) throw new InvalidOperationException("Window content is not a FrameworkElement.");
        int width = (int)Math.Ceiling(root.ActualWidth);
        int height = (int)Math.Ceiling(root.ActualHeight);
        if (width < 100 || height < 100) throw new InvalidOperationException($"Invalid render size {width}x{height}.");

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string target = Path.Combine(directory, name + ".png");
        using (FileStream stream = File.Create(target))
        {
            encoder.Save(stream);
        }
        Note(name, $"rendered {width}x{height} {new FileInfo(target).Length:n0} bytes; title={PageTitle.Text}; scroll={MainScroll.VerticalOffset:0}/{MainScroll.ScrollableHeight:0}");
        await Task.CompletedTask;
    }

    private void LogOverviewValues()
    {
        Note("today-values",
            $"hero='{HeroTotalText.Text}' sub='{HeroSubText.Text}' count='{HeroAppCountText.Text}' compare='{CompareText.Text}' " +
            $"range='{PeriodRangeLabel.Text}' hint='{PeriodRangeHint.Text}' donut='{DonutCenterValue.Text}' game='{GameDonutText.Text}' daily='{DailyDonutText.Text}' " +
            $"champion='{ChampionName.Text}' share='{ChampionShareText.Text}' status='{StatusTitle.Text}/{StatusDetail.Text}'");
        Note("today-insights",
            $"time='{Insight1Value.Text}' avg='{Insight2Value.Text}' apps='{Insight3Value.Text}' list={RankingList.Items.Count}");
    }

    private void Note(string name, string message)
    {
        // Each line is immediately flushed so a crash still leaves the last completed step.
        string? dir = _snapshotDirectory;
        if (string.IsNullOrEmpty(dir)) return;
        try { File.AppendAllText(Path.Combine(dir!, "qa.txt"), $"{name}: {message}{Environment.NewLine}"); } catch { }
    }
}
#endif
