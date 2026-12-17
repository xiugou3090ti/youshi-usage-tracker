using System;
using System.Collections.Generic;
using System.Globalization;

namespace YouShi;

/// <summary>
/// Small, dependency-free UI localizer. Chinese is the source language and English is the
/// alternative. Only user-visible strings belong here; on-disk names and log lines stay stable.
/// </summary>
public static class Loc
{
    public const string Chinese = "zh-CN";
    public const string English = "en-US";

    private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        // Window, navigation, background status
        ["游时 — 你的时间账本"] = "YouShi — Your Time Ledger",
        ["游时"] = "YouShi",
        ["你的时间账本"] = "Your time ledger",
        ["数据总览"] = "Overview",
        ["时长总览"] = "Time overview",
        ["统计周期"] = "Periods",
        ["按天统计"] = "Daily stats",
        ["按周统计"] = "Weekly stats",
        ["按月统计"] = "Monthly stats",
        ["应用"] = "Apps",
        ["应用管理"] = "App management",
        ["偏好设置"] = "Preferences",
        ["设置"] = "Settings",
        ["后台记录"] = "Background tracking",
        ["记录中"] = "Recording",
        ["后台待命中"] = "Standing by",
        ["已暂停"] = "Paused",
        ["开机自启动"] = "Launch at startup",
        ["登录后自动记录"] = "Record after sign-in",
        ["登录 Windows 后自动启动，并在托盘中安静记录"] = "Launch after you sign in to Windows and record quietly in the tray",
        ["关闭窗口后仍在后台记录；右键托盘图标可暂停或退出。"] = "Closing this window keeps tracking. Right-click the tray icon to pause or exit.",

        // Overview chrome, period strip, hero
        ["今日概览"] = "Today",
        ["清楚每一段时间的去向，只记录你选择的应用。"] = "See where your time goes — only the apps you choose are tracked.",
        ["暂停记录"] = "Pause tracking",
        ["继续记录"] = "Resume tracking",
        ["暂停后不统计任何应用，再点一次继续记录"] = "Pause tracking for all apps. Click again to resume.",
        ["回到今天"] = "Go to today",
        ["‹ 上一周期"] = "‹ Previous",
        ["下一周期 ›"] = "Next ›",
        ["总亮屏时长"] = "Total screen-on time",
        ["较上一周期"] = "vs previous period",
        ["0 分钟"] = "0 min",
        ["屏幕点亮后自动累计 · 与打开的应用数量无关"] = "Screen-on time only · independent of open apps",
        ["屏幕点亮才计时 · 与打开的应用数量无关"] = "Screen-on time only · independent of open apps",
        ["还没有应用记录"] = "No app activity yet",
        ["今日 · 亮屏分布"] = "Today · Screen-on time",
        ["本周 · 每日亮屏"] = "This week · Daily screen-on",
        ["本月 · 每日亮屏"] = "This month · Daily screen-on",
        ["当日 · 亮屏分布"] = "Day · Screen-on time",
        ["当周 · 每日亮屏"] = "Week · Daily screen-on",
        ["当月 · 每日亮屏"] = "Month · Daily screen-on",
        ["悬停柱状图查看明细"] = "Hover over the chart for details",
        ["亮屏时长"] = "Screen-on",
        ["暂无记录"] = "No data",
        ["亮屏总时长只按屏幕点亮时间累计，不叠加应用时长；应用仅在已启用且亮屏时计时，熄屏、锁屏和睡眠均不计入。"] = "Total screen-on time is counted once, independent of app runtime. Apps count only while enabled and the screen is on; screen-off, locked, and sleep time are excluded.",

        // Category donut, champion, ranking, insights
        ["游戏与日用"] = "Games & Daily",
        ["按运行时长占比"] = "Share of total app runtime",
        ["游戏"] = "Games",
        ["日用"] = "Daily",
        ["开始记录后显示分类占比"] = "Shares appear after tracking starts",
        ["时长冠军"] = "Top app",
        ["今日"] = "Today",
        ["开始使用后显示最常运行的应用"] = "Your most-used app will appear here",
        ["应用时长排行"] = "App time ranking",
        ["这一段时间还没有运行记录"] = "No app activity in this period",
        ["打开已启用的游戏或日用软件，时长会自动出现在这里。"] = "Open an enabled game or daily app and its time will appear here.",
        ["本期洞察"] = "Period insights",
        ["从时长里，看见你的习惯"] = "Spot your habits in your time",
        ["亮屏最活跃时段"] = "Peak screen-on hour",
        ["亮屏数据积累后自动生成"] = "Appears as screen-on data builds up",
        ["日均亮屏时长"] = "Daily screen-on average",
        ["按自然日计算"] = "Across calendar days",
        ["有记录的应用"] = "Apps with activity",
        ["只统计已启用的应用"] = "Enabled apps only",

        // Period names and subheaders
        ["本周"] = "This week",
        ["本月"] = "This month",
        ["本期"] = "This period",
        ["历史周"] = "Past week",
        ["历史月"] = "Past month",
        ["本周概览"] = "This week",
        ["本月概览"] = "This month",
        ["按周统计"] = "Weekly stats",
        ["按月统计"] = "Monthly stats",
        ["按天统计"] = "Daily stats",
        ["以周为单位回看亮屏时长，也看清每款应用各自的运行时间。"] = "Review screen-on time by week and see how long each app ran.",
        ["以月为单位回看亮屏时长，也看清每款应用各自的运行时间。"] = "Review screen-on time by month and see how long each app ran.",
        ["清楚每一段时间的去向，只记录你选择的应用。"] = "See where your time goes — only the apps you choose are tracked.",
        ["旧版记录不含亮屏时长，升级后开始累计"] = "Older records lack screen-on time; counting starts now.",
        ["暂无亮屏数据"] = "No screen-on data",
        ["占亮屏"] = "of screen-on",
        ["占本期"] = "of runtime",
        ["当前周期"] = "Current period",
        ["日均亮屏"] = "Daily screen-on average",

        // App management
        ["只记录你选择的应用；默认关闭的项目、系统窗口和其他软件都不会进入时长统计。"] = "Only the apps you choose are tracked. Disabled items, system windows, and other software never count.",
        ["选择要记录的应用"] = "Choose apps to track",
        ["只统计已启用的游戏和日用软件；系统应用与未启用的项目永不进入时长。"] = "Only enabled games and daily apps are counted. System apps and disabled items are never tracked.",
        ["扫描本机应用"] = "Scan this PC",
        ["重新扫描开始菜单与当前可见窗口，将新发现的应用加入列表（默认不启用）"] = "Rescan Start menu shortcuts and visible windows. Newly found apps are added but stay disabled.",
        ["＋ 添加应用"] = "＋ Add app",
        ["搜索应用名称或程序…"] = "Search apps or programs…",
        ["分类 · 点击切换"] = "Category",
        ["启用记录"] = "Tracking",
        ["点击在游戏 / 日用之间切换"] = "Click to switch between Games and Daily",
        ["打开或关闭这款应用的时长记录"] = "Turn time tracking on or off for this app",
        ["从列表中移除"] = "Remove from list",
        ["没有找到匹配的应用"] = "No matching apps",
        ["关闭开关只会停止后续计时，已有记录会保留；移除应用后，重新添加同一程序即可恢复历史统计。"] = "Turning an app off stops future tracking but keeps its history. If you remove an app, add the same program again to restore its history.",

        // Dialogs and notifications
        ["添加应用"] = "Add app",
        ["选一款想记录的游戏或日用软件，添加后会立即启用。"] = "Choose a game or daily app to track. It will be enabled right away.",
        ["应用名称"] = "App name",
        ["程序路径（.exe）"] = "Program path (.exe)",
        ["浏览…"] = "Browse…",
        ["分类"] = "Category",
        ["日用软件"] = "Daily app",
        ["取消"] = "Cancel",
        ["添加并开始记录"] = "Add and start tracking",
        ["移除应用？"] = "Remove app?",
        ["保留"] = "Keep",
        ["确认移除"] = "Remove",
        ["选择要添加的程序"] = "Choose a program to add",
        ["程序文件 (*.exe)|*.exe|可执行文件 (*.com)|*.com|所有文件 (*.*)|*.*"] = "Programs (*.exe)|*.exe|Applications (*.com)|*.com|All files (*.*)|*.*",
        ["请填写应用名称。"] = "Please enter an app name.",
        ["请填写完整的程序路径（.exe 或 .com）。"] = "Please enter a full program path (.exe or .com).",
        ["需要填写完整的程序路径（例如 C:\\Apps\\MyApp.exe）。"] = "Enter a full program path (for example C:\\Apps\\MyApp.exe).",
        ["找不到这个程序文件，请检查路径是否正确。"] = "That program file wasn’t found. Check the path and try again.",
        ["这个文件不是可执行程序，请选择 .exe 或 .com 文件。"] = "That file isn’t an executable. Choose an .exe or .com file.",
        ["这款应用没有加入列表，请先添加它。"] = "This app isn’t in the list yet. Add it first.",
        ["一款应用同一时间只记录一次，请换一个程序路径。"] = "An app can only be tracked once. Choose a different program path.",
        ["已添加「{0}」，现在可以开始记录了。"] = "Added “{0}”. It’s ready to track.",
        ["这个程序已经在列表里了，无需重复添加。"] = "That program is already in the list.",
        ["这个程序已经在列表里，当前已处于启用状态。"] = "That program is already in the list and enabled.",
        ["这个程序已经在列表里，已重新启用记录。"] = "That program was already in the list. Tracking is enabled again.",
        ["已开始记录「{0}」"] = "Started tracking “{0}”",
        ["已暂停记录「{0}」"] = "Paused tracking for “{0}”",
        ["正在继续记录「{0}」"] = "Tracking “{0}” again",
        ["已将「{0}」改为日用软件。"] = "“{0}” is now a daily app.",
        ["已将「{0}」改为游戏。"] = "“{0}” is now a game.",
        ["已移除「{0}」。历史记录仍会保留。"] = "Removed “{0}”. Its history is kept.",
        ["共找到 {0} 款新应用（已加入并关闭）；另有 {1} 款移除过的应用已重新加入，请确认是否启用。"] = "Found {0} new apps (added but disabled). {1} previously removed apps were restored — review whether to enable them.",
        ["扫描完成，已启用应用的状态保持不变。"] = "Scan complete. Enabled apps were left unchanged.",
        ["记录已暂停，请先点击“继续记录”。"] = "Tracking is paused. Click “Resume tracking” first.",
        ["列表已刷新，没有发现新的应用。"] = "The list is up to date — no new apps were found.",
        ["无法读取这款应用的信息，请检查程序路径。"] = "Couldn’t read this app’s information. Check the program path.",
        ["未能更新开机自启动设置，请确认系统允许写入启动项。"] = "Couldn’t update the startup setting. Check that Windows allows startup changes.",
        ["未能保存设置，请检查存储目录的写入权限。"] = "Couldn’t save settings. Check that the data folder is writable.",
        ["无法打开应用列表：{0}"] = "Couldn’t open the app list: {0}",
        ["无法保存开机自启动设置：{0}"] = "Couldn’t save the startup setting: {0}",

        // Insights
        ["该时段共 {0}"] = "{0} in this hour",
        ["按下「亮屏」标记的竖向柱，累计屏幕点亮的时间。"] = "Each bar is the time your screen was on in that hour.",
        ["有数据的 {0} 个自然日中，平均每天亮屏。"] = "Average screen-on time across {0} day(s) with records.",
        ["点开应用后，这里会显示你分别在游戏和日用软件上花了多久。"] = "Once you open an app, this shows how long you spent in games and daily apps.",
        ["其中最常用的是「{0}」，本期共 {1}。"] = "Most used: “{0}”, for {1} this period.",
        ["已启用的游戏或日用软件，只有它们在亮屏时运行才会累计时长。"] = "Only enabled games and daily apps count, and only while your screen is on.",

        // Settings
        ["偏好设置"] = "Preferences",
        ["选择界面语言。更改会立即生效，并自动保存到本机。"] = "Choose your interface language. Changes apply instantly and are saved on this PC.",
        ["显示语言"] = "Display language",
        ["选择你阅读起来最舒服的语言。所有页面、提示和托盘菜单都会同步切换。"] = "Pick the language that feels most natural to you. Pages, messages, and the tray menu switch together.",
        ["中文界面"] = "Chinese interface",
        ["使用简体中文显示所有页面和托盘菜单。"] = "Show all pages and tray menus in Simplified Chinese.",
        ["英文界面"] = "English interface",
        ["使用英文显示所有页面和托盘菜单。"] = "Show all pages and tray menus in English.",
        ["更改立即生效，语言偏好会保存在本机设置中，不会影响你的时长数据。"] = "Changes apply immediately. Your language preference is saved on this PC and never touches your usage data.",
        ["语言覆盖范围"] = "What switches with the language",
        ["切换语言会同步更新界面上的这些内容："] = "Switching updates all of these together:",
        ["窗口与统计"] = "Window & stats",
        ["导航、统计卡片、图表提示与洞察。"] = "Navigation, stat cards, chart tooltips, and insights.",
        ["应用与菜单"] = "Apps & menus",
        ["应用管理、对话框、操作提示与系统托盘。"] = "App management, dialogs, notifications, and the tray menu.",
        ["数据保持不变"] = "Your data stays",
        ["应用列表与所有历史时长不受切换影响。"] = "Your app list and all tracked history don’t change.",
        ["当前支持：简体中文、English"] = "Available languages: Simplified Chinese, English",

        // Tray menu and notifications
        ["打开游时"] = "Open YouShi",
        ["开机自动启动"] = "Start with Windows",
        ["退出游时"] = "Exit YouShi",
        ["游时 · 已暂停记录"] = "YouShi · Tracking paused",
        ["游时 · 锁屏暂停"] = "YouShi · Locked",
        ["游时 · 正在记录"] = "YouShi · Tracking",
        ["游时启动失败："] = "YouShi couldn’t start:",
        ["已开启开机自启动。"] = "Start with Windows is on.",
        ["已关闭开机自启动。"] = "Start with Windows is off.",
        ["游时仍在后台记录"] = "YouShi is still tracking in the background",
        ["双击托盘中的游时图标可重新打开；右键可暂停或退出。"] = "Double-click the tray icon to reopen YouShi. Right-click it to pause or exit.",
        ["继续记录"] = "Resume tracking",
        ["暂停记录"] = "Pause tracking",
        ["退出"] = "Exit",
        ["游时正在运行"] = "YouShi is running",
        ["游时 · 屏幕使用时长"] = "YouShi · Screen time",
        ["游时会继续在后台累计时长。"] = "YouShi keeps tracking in the background.",
        ["后台计时已暂停"] = "Background tracking is paused",
        ["游时正在后台记录屏幕使用时长。"] = "YouShi is recording screen time in the background.",
        ["恢复记录"] = "Resume tracking",
        ["暂停记录"] = "Pause tracking",
        ["你已退出游时。"] = "YouShi is closing.",
        ["点击托盘图标再次打开。"] = "Click the tray icon to open it again.",

        // Live status, localized dynamic messages and values
        ["全部"] = "All",
        ["中"] = "中",
        ["简体中文"] = "Simplified Chinese",
        ["今天"] = "Today",
        ["亮屏"] = "Screen-on",
        ["其他"] = "Other",
        ["暂无"] = "None",
        ["已移除"] = "Removed",
        ["已移除的应用"] = "Removed app",
        ["准备中"] = "Preparing",
        ["正在初始化记录服务"] = "Starting the tracking service",
        ["未能保存设置："] = "Couldn’t save settings: ",
        ["暂停期间不计入时长，点右上角可继续"] = "Time isn’t counted while paused. Use the top-right button to resume.",
        ["已锁定"] = "Locked",
        ["锁屏或会话断开期间不会计时"] = "No time is counted while the PC is locked or the session is disconnected",
        ["屏幕已关闭"] = "Screen is off",
        ["熄屏期间不计入亮屏时长或应用时长"] = "No screen-on or app time is counted while the display is off",
        ["正在使用：{0}"] = "Using: {0}",
        ["{0} 款已启用的应用正在运行"] = "{0} enabled apps are running",
        ["后台待命中，仅统计已启用的应用"] = "Standing by — only enabled apps are tracked",
        ["只记录你选择的应用：默认关闭的项目、系统窗口和其他软件都不会进入时长统计。"] = "Only the apps you choose are tracked. Disabled apps, system windows, and other software never count.",
        ["选择界面语言，重启后也会记住这一选择。"] = "Choose your interface language. Your choice is remembered after a restart too.",
        ["亮屏总时长独立计时，同时看清每一款应用各自运行了多久。"] = "Screen-on time is counted independently, and you can see how long each app ran.",
        ["今天 · 实时更新"] = "Today · Updates live",
        ["历史日期 · 已结算"] = "Past day · Closed",
        ["历史周 · 共 7 天"] = "Past week · 7 days",
        ["历史月份 · 共 {0} 天"] = "Past month · {0} days",
        ["较上一周期 · 暂无对比"] = "vs previous period · No comparison yet",
        ["较上一周期 · 新增记录"] = "vs previous period · New activity",
        ["较上一周期 · 基本持平"] = "vs previous period · About the same",
        ["亮屏计时已暂停，点右上角可继续"] = "Screen-on timer paused · resume from the top-right button",
        ["屏幕已关闭，亮屏后继续计时"] = "Screen is off · the screen-on timer resumes once it’s lit",
        ["游戏占比"] = "Games",
        ["当前记录全部来自日用软件"] = "All runtime is from daily apps",
        ["当前记录全部来自游戏"] = "All runtime is from games",
        ["亮屏分时数据积累后自动生成"] = "Hourly screen-on insights will appear here",
        ["设置开机自启动失败："] = "Couldn’t update startup: ",
        ["已保存开机自启动开关（测试模式未写入系统启动项）。"] = "Startup preference saved (test mode: Windows startup wasn’t changed).",
        ["已关闭开机自启动开关（测试模式）。"] = "Startup disabled (test mode).",
        ["注册表启动项被系统限制，已改用“启动”文件夹设置开机自启。登录 Windows 后会在后台安静记录。"] = "The registry startup entry is restricted, so YouShi now uses your Startup folder instead. It records quietly after you sign in to Windows.",
        ["已开启开机自启动，登录 Windows 后会在后台安静记录。"] = "Start with Windows is on. YouShi will record quietly in the background after sign-in.",
        ["列表里还没有应用，点击“添加应用”或“扫描本机应用”开始。"] = "No apps yet. Choose “Add app” or “Scan this PC” to get started.",
        ["没有找到匹配的应用，试试别的关键词或筛选条件。"] = "No matching apps. Try another search or filter.",
        ["已启用「{0}」，后续运行时间会计入统计。"] = "Enabled “{0}”. Future runtime will be tracked.",
        ["已暂停记录「{0}」，已有历史时长会保留。"] = "Paused tracking for “{0}”. Existing history is kept.",
        ["已将「{0}」切换为{1}。"] = "Changed “{0}” to {1}.",
        ["移除「{0}」？"] = "Remove “{0}”?",
        ["移除后不再记录这款应用，但已经保存的历史时长仍会保留。之后重新添加同一程序，就能恢复历史统计。"] = "This app will no longer be tracked, but its saved history is kept. Add the same program again later to restore its stats.",
        ["已移除「{0}」，历史时长仍会保留。"] = "Removed “{0}”. Its history is kept.",
        ["扫描完成，新发现 {0} 款应用，已加入列表（默认未启用）。"] = "Scan complete. {0} new apps added (off by default).",
        ["扫描完成，没有发现新的应用。"] = "Scan complete. No new apps found.",
        ["扫描应用失败："] = "Couldn’t scan apps: ",
        ["选择要记录的游戏或日用软件"] = "Choose a game or daily app to track",
        ["应用程序 (*.exe)|*.exe|所有文件 (*.*)|*.*"] = "Programs (*.exe)|*.exe|All files (*.*)|*.*",
        ["请填写或浏览选择程序路径（.exe）。"] = "Enter or browse for a program path (.exe).",
        ["路径格式不正确，请重新选择程序文件。"] = "That path isn’t valid. Choose the program file again.",
        ["找不到这个程序，请检查路径是否正确。"] = "Couldn’t find that program. Check the path and try again.",
        ["请选择 .exe 程序文件。"] = "Choose an .exe program file.",
        ["列表中已经有了「{0}」（同名程序只需添加一次）。"] = "“{0}” is already in the list (each program only needs to be added once).",
        ["已添加「{0}」并开始记录。"] = "Added “{0}” and started tracking.",

        // Initial XAML placeholders (replaced on the first refresh)
        ["2026年12月17日 · 星期四"] = "December 17, 2026 · Thursday",
        ["按运行时长 · 今日"] = "By runtime · Today",
        ["0 款"] = "0 apps",
        ["共 0 款 · 已启用 0 款"] = "0 apps · 0 enabled",
        ["总亮屏时长只按屏幕点亮时间累计，不叠加应用时长；应用仅在已启用且亮屏时计时，熄屏、锁屏和睡眠均不计入。"] = "Total screen-on time is counted once, independent of app runtime. Apps count only while enabled and the screen is on; screen-off, locked, and sleep time are excluded.",
    };

    public static string Current { get; private set; } = Chinese;
    public static bool IsEnglish => Current == English;

    public static void Initialize(string? language)
    {
        Current = NormalizeLanguage(language);
    }

    public static string NormalizeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return Chinese;
        var value = language.Trim().Replace('_', '-');
        if (value.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return English;
        return Chinese;
    }

    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Current);

    /// <summary>Translate a source string. Unknown strings are returned unchanged.</summary>
    public static string T(string chinese)
    {
        if (string.IsNullOrEmpty(chinese) || !IsEnglish) return chinese;
        return En.TryGetValue(chinese, out var english) ? english : chinese;
    }

    /// <summary>Translate a format template and format its arguments with the active culture.</summary>
    public static string F(string chineseTemplate, params object?[] args)
    {
        var template = T(chineseTemplate);
        return string.Format(Culture, template, args);
    }

    public static string N(long count, string singularEn, string pluralEn)
        => IsEnglish ? (count == 1 ? singularEn : pluralEn) : string.Empty;

    public static bool HasEnglish(string chinese) => En.ContainsKey(chinese);
}
