using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using YouShi.Services;

namespace YouShi;

public partial class App : Application
{
    private UsageStore? _store;
    private TrackerService? _tracker;
    private TrayService? _tray;
    private MainWindow? _window;

    private Mutex? _mutex;
    private bool _ownsMutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _registeredWait;

    private bool _exiting;
    private bool _trayHintShown;
    private (bool Paused, bool Locked, bool AutoStart)? _lastTrayState;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool startMinimized = false;
        bool testMode = false;
        string? dataDirArg = null;
        string? snapshotDir = null;
        string? languageTourDir = null;
        string? startupSelfTestPath = null;
        for (int i = 0; i < e.Args.Length; i++)
        {
            string arg = e.Args[i];
            if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
            {
                startMinimized = true;
            }
            else if (string.Equals(arg, "--test-dir", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(arg, "--data-dir", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= e.Args.Length)
                {
                    MessageBox.Show("缺少数据目录参数。\n用法：YouShi.exe --data-dir \"D:\\MyData\"", "游时", MessageBoxButton.OK, MessageBoxImage.Warning);
                    Shutdown(2);
                    return;
                }
                dataDirArg = e.Args[++i];
                if (arg.Equals("--test-dir", StringComparison.OrdinalIgnoreCase)) testMode = true;
            }
            else if (string.Equals(arg, "--no-integration", StringComparison.OrdinalIgnoreCase))
            {
                testMode = true;
            }
            else if (string.Equals(arg, "--snapshots", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                snapshotDir = e.Args[++i];
                testMode = true;
            }
            else if (string.Equals(arg, "--language-tour", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                languageTourDir = e.Args[++i];
                testMode = true;
            }
            else if (string.Equals(arg, "--startup-selftest", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                startupSelfTestPath = e.Args[++i];
            }
        }

#if DEBUG
        if (string.IsNullOrWhiteSpace(startupSelfTestPath))
        {
            // Lets a normal Explorer launch exercise the real user context without command-line arguments.
            string marker = System.IO.Path.Combine(AppContext.BaseDirectory, ".startup-selftest");
            try
            {
                if (File.Exists(marker)) startupSelfTestPath = File.ReadAllText(marker).Trim();
            }
            catch { }
        }
#endif

        string dataDir;
        string dataDirNotice;
        try
        {
            dataDir = DataDirectoryResolver.Resolve(dataDirArg, out dataDirNotice);
        }
        catch (Exception ex)
        {
            MessageBox.Show("游时启动失败：\n" + ex.Message, "游时", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        string instanceKey = ShortHash(dataDir);

        // Only one copy may record a given data directory; a second launch simply wakes the first one.
        try
        {
            _mutex = new Mutex(true, "Local\\YouShi.SingleInstance." + instanceKey, out bool createdNew);
            _ownsMutex = createdNew;
            if (!createdNew)
            {
                SignalExistingInstance(instanceKey);
                Shutdown(0);
                return;
            }
        }
        catch
        {
            // If the mutex is unavailable, keep going; the app still works for this session.
            _mutex = null;
            _ownsMutex = false;
        }

        StartupService.IntegrationEnabled = !testMode;

        try
        {
            _store = new UsageStore(dataDir);
            _store.Initialize();
            Loc.Initialize(_store.Settings.Language);
            if (!string.IsNullOrWhiteSpace(dataDirNotice)) _store.Log(dataDirNotice);

            if (!testMode)
            {
                bool registered = StartupService.IsRegistered();
                if (_store.Settings.AutoStart != registered)
                {
                    _store.Settings.AutoStart = registered;
                    _store.SaveSettings();
                }
            }

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\YouShi.ShowWindow." + instanceKey);
            _registeredWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) =>
            {
                Dispatcher.BeginInvoke(new Action(ShowMainWindow));
            }, null, Timeout.Infinite, false);

            _window = new MainWindow(_store);
            _window.HiddenToTray += OnWindowHiddenToTray;
            _window.AutoStartChanged += OnAutoStartChanged;
            _window.LanguageChanged += OnLanguageChanged;

            _tracker = new TrackerService(_store);
            _tracker.Updated += UpdateTray;
            _window.AttachTracker(_tracker);

#if DEBUG
            if (!string.IsNullOrWhiteSpace(startupSelfTestPath))
            {
                RunStartupSelfTest(startupSelfTestPath!);
                return;
            }
            if (!string.IsNullOrWhiteSpace(languageTourDir))
            {
                // Development-only live language switch check; never compiled into Release.
                _ = RunLanguageTourAsync(languageTourDir!);
                return;
            }
            if (!string.IsNullOrWhiteSpace(snapshotDir))
            {
                // Development-only layout preview: render the real window off-screen without sampling.
                _ = RunSnapshotModeAsync(snapshotDir!);
                return;
            }
#endif

            _tray = new TrayService();
            _tray.ShowRequested += () => Dispatcher.BeginInvoke(new Action(ShowMainWindow));
            _tray.TogglePauseRequested += () => Dispatcher.BeginInvoke(new Action(() => _window?.TogglePause()));
            _tray.ToggleAutoStartRequested += () => Dispatcher.BeginInvoke(new Action(() => _window?.ToggleAutoStartFromTray()));
            _tray.ExitRequested += () => Dispatcher.BeginInvoke(new Action(ExitApplication));

            UpdateTray();
            _tracker.Start();

            // On the very first run always show the window so the user can review the chosen apps.
            if (!startMinimized || _store.IsFirstRun)
            {
                _window.Show();
                if (!string.IsNullOrWhiteSpace(dataDirNotice))
                {
                    _window.ShowNotice("首选数据位置不可写，已自动改存到：\n" + dataDir);
                }
            }
        }
        catch (Exception ex)
        {
            try { _store?.Log("启动失败：" + ex); } catch { }
            MessageBox.Show(Loc.T("游时启动失败：") + "\n" + ex.Message, Loc.T("游时"), MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static string ShortHash(string value)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(value.ToLowerInvariant()));
        return Convert.ToHexString(hash, 0, 8);
    }

    private static void SignalExistingInstance(string key)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                using EventWaitHandle existing = EventWaitHandle.OpenExisting("Local\\YouShi.ShowWindow." + key);
                existing.Set();
                return;
            }
            catch
            {
                Thread.Sleep(120);
            }
        }
    }

    private void UpdateTray()
    {
        if (_tray == null || _tracker == null || _store == null) return;
        var state = (_tracker.IsPaused, _tracker.IsLocked, _store.Settings.AutoStart);
        if (_lastTrayState == state) return;
        _lastTrayState = state;
        _tray.UpdateState(state.IsPaused, state.IsLocked, state.AutoStart);
    }

    private void OnAutoStartChanged()
    {
        _lastTrayState = null;
        UpdateTray();
        if (_window != null && !_window.IsVisible)
        {
            bool on = _store?.Settings.AutoStart ?? false;
            _tray?.ShowBalloon(Loc.T("游时"), Loc.T(on ? "已开启开机自启动。" : "已关闭开机自启动。"));
        }
    }

    private void OnLanguageChanged()
    {
        _lastTrayState = null;
        _tray?.ApplyLanguage();
        UpdateTray();
    }

    private void OnWindowHiddenToTray()
    {
        if (_trayHintShown) return;
        _trayHintShown = true;
        _tray?.ShowBalloon(Loc.T("游时仍在后台记录"), Loc.T("双击托盘中的游时图标可重新打开；右键可暂停或退出。"));
    }

    private void ShowMainWindow()
    {
        if (_window == null) return;
        if (!_window.IsVisible) _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        _window.Focus();
    }

#if DEBUG
    private void RunStartupSelfTest(string reportPath)
    {
        var report = new System.Text.StringBuilder();
        try
        {
            report.AppendLine("pid=" + Environment.ProcessId);
            report.AppendLine("exe=" + StartupService.CurrentExePath);
            report.AppendLine("before=" + StartupService.IsRegistered());
            bool onOk = StartupService.TrySetEnabled(true, out bool usedFolder, out string onError);
            report.AppendLine("during=" + StartupService.IsRegistered());
            report.AppendLine("onOk=" + onOk);
            report.AppendLine("usedFolder=" + usedFolder);
            report.AppendLine("onError=" + onError);
            bool offOk = StartupService.TrySetEnabled(false, out _, out string offError);
            report.AppendLine("offOk=" + offOk);
            report.AppendLine("offError=" + offError);
            report.AppendLine("after=" + StartupService.IsRegistered());
            report.AppendLine(onOk && offOk && !StartupService.IsRegistered() ? "STARTUP_SELFTEST_PASS" : "STARTUP_SELFTEST_FAIL");
        }
        catch (Exception ex)
        {
            report.AppendLine("exception=" + ex);
        }
        try { File.WriteAllText(reportPath, report.ToString()); } catch { }
        Dispatcher.BeginInvoke(new Action(ExitApplication));
    }

    private async System.Threading.Tasks.Task RunSnapshotModeAsync(string snapshotDir)
    {
        try
        {
            await _window!.RunSnapshotTourAsync(snapshotDir);
        }
        catch (Exception ex)
        {
            try { _store?.Log("截图自检失败：" + ex); } catch { }
        }
        finally
        {
            ExitApplication();
        }
    }

    private async System.Threading.Tasks.Task RunLanguageTourAsync(string snapshotDir)
    {
        try
        {
            await _window!.RunLanguageTourAsync(snapshotDir);
        }
        catch (Exception ex)
        {
            try { _store?.Log("语言切换自检失败：" + ex); } catch { }
        }
        finally
        {
            ExitApplication();
        }
    }
#endif

    private void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        if (_window != null) _window.AllowClose();
        Shutdown(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_window != null)
        {
            _window.HiddenToTray -= OnWindowHiddenToTray;
            _window.AutoStartChanged -= OnAutoStartChanged;
            _window.LanguageChanged -= OnLanguageChanged;
        }
        if (_tracker != null)
        {
            _tracker.Updated -= UpdateTray;
            _tracker.Dispose();
            _tracker = null;
        }
        try { _window?.CloseForExit(); } catch { }
        _window = null;
        try { _tray?.Dispose(); } catch { }
        _tray = null;
        try { _registeredWait?.Unregister(null); } catch { }
        _registeredWait = null;
        try { _showEvent?.Dispose(); } catch { }
        _showEvent = null;
        try
        {
            if (_ownsMutex && _mutex != null) _mutex.ReleaseMutex();
        }
        catch { }
        try { _mutex?.Dispose(); } catch { }
        _mutex = null;
        base.OnExit(e);
    }
}
