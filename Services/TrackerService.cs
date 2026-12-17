using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Microsoft.Win32;

namespace YouShi.Services;

/// <summary>
/// Samples windows once a second. ScreenOnSeconds accumulates once per lit-display tick,
/// independently of app count. RunSeconds accumulates for every enabled app that owns a
/// visible main window; ForegroundSeconds accumulates only for the foreground app.
/// Pauses while locked, while the display is off, or when the user paused recording.
/// </summary>
public sealed class TrackerService : IDisposable
{
    private readonly UsageStore _store;
    private readonly DisplayStateMonitor _display;
    private readonly DispatcherTimer _timer;
    private Dictionary<string, TrackedApp> _enabled = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _runningIds = new(StringComparer.OrdinalIgnoreCase);
    private string? _foregroundId;
    private DateTime _lastTick;
    private int _ticksSinceSave;
    private bool _disposed;
    private bool _lastActive;

    public bool IsLocked { get; private set; }
    public bool IsPaused => _store.Settings.Paused;
    public IReadOnlyCollection<string> RunningIds => _runningIds;
    public string? ForegroundId => _foregroundId;
    public bool IsRecordingNow => !IsPaused && !IsLocked;
    public bool IsDisplayOn => _display.IsOn;
    public bool IsDisplayStateAvailable => _display.IsSupported;

    /// <summary>Raised on the UI thread whenever durations or running state changed.</summary>
    public event Action? Updated;

    public TrackerService(UsageStore store)
    {
        _store = store;
        _display = new DisplayStateMonitor(_store.Log);
        ReloadApps();
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _timer.Tick += (_, _) => Tick();
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public void Start()
    {
        _lastTick = DateTime.Now;
        _timer.Start();
    }

    public void ReloadApps()
    {
        _enabled = new Dictionary<string, TrackedApp>(StringComparer.OrdinalIgnoreCase);
        foreach (TrackedApp app in _store.Settings.Apps)
        {
            if (app.Enabled && !string.IsNullOrWhiteSpace(app.Id))
                _enabled[app.Id] = app;
        }
    }

    /// <summary>Called by UI after toggling an app. Removes running ids that are no longer tracked.</summary>
    public void AfterAppsChanged()
    {
        ReloadApps();
        _runningIds.RemoveWhere(id => !_enabled.ContainsKey(id));
        if (_foregroundId != null && !_enabled.ContainsKey(_foregroundId)) _foregroundId = null;
        _lastTick = DateTime.Now;
        Updated?.Invoke();
    }

    public void SetPaused(bool paused)
    {
        if (_store.Settings.Paused == paused) return;
        _store.Settings.Paused = paused;
        _store.SaveSettings();
        _store.SaveUsage();
        _lastTick = DateTime.Now;
        if (paused)
        {
            _runningIds.Clear();
            _foregroundId = null;
        }
        _store.Log(paused ? "用户暂停记录。" : "用户继续记录。");
        Updated?.Invoke();
    }

    private void Tick()
    {
        if (_disposed) return;
        DateTime now = DateTime.Now;

        WindowSnapshot snapshot;
        try
        {
            snapshot = WindowSampler.Capture();
        }
        catch (Exception ex)
        {
            _store.Log("窗口采样失败：" + ex.Message);
            _lastTick = now;
            return;
        }

        var newRunning = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string exe in snapshot.VisibleExeNames)
        {
            if (_enabled.TryGetValue(exe, out TrackedApp? app))
                newRunning.Add(app.Id);
        }

        string? newForeground = null;
        if (!string.IsNullOrEmpty(snapshot.ForegroundExeName) && _enabled.TryGetValue(snapshot.ForegroundExeName, out TrackedApp? fgApp))
            newForeground = fgApp.Id;

        double elapsed = (now - _lastTick).TotalSeconds;
        _lastTick = now;

        bool allowed = IsRecordingNow && elapsed > 0 && elapsed <= 5.0;
        bool active = allowed && _display.IsOn;
        bool runningChanged = !newRunning.SetEquals(_runningIds);
        bool foregroundChanged = !string.Equals(newForeground, _foregroundId, StringComparison.OrdinalIgnoreCase);
        bool activeChanged = active != _lastActive;

        if (active)
        {
            if (elapsed > 0.01)
            {
                DayUsage day = _store.GetOrCreateDay(now);
                int hour = now.Hour;
                // This counter is driven by display power, never by summing app durations.
                day.ScreenOnSeconds = (day.ScreenOnSeconds ?? 0) + elapsed;
                if (day.ScreenOnHourly == null || day.ScreenOnHourly.Length != 24)
                    day.ScreenOnHourly = new double[24];
                if (hour >= 0 && hour < 24)
                    day.ScreenOnHourly[hour] += elapsed;

                foreach (string id in newRunning)
                {
                    if (!day.Apps.TryGetValue(id, out AppDayUsage? usage))
                    {
                        usage = new AppDayUsage();
                        day.Apps[id] = usage;
                    }
                    usage.RunSeconds += elapsed;
                    if (hour >= 0 && hour < 24)
                        usage.Hourly[hour] += elapsed;
                }
                if (newForeground != null && newRunning.Contains(newForeground))
                {
                    if (!day.Apps.TryGetValue(newForeground, out AppDayUsage? fgUsage))
                    {
                        fgUsage = new AppDayUsage();
                        day.Apps[newForeground] = fgUsage;
                    }
                    fgUsage.ForegroundSeconds += elapsed;
                }

                _ticksSinceSave++;
                if (_ticksSinceSave >= 10 || runningChanged || activeChanged)
                {
                    _store.SaveUsage();
                    _ticksSinceSave = 0;
                }
            }
        }
        else
        {
            if (elapsed > 5.0 && !IsPaused && !IsLocked)
            {
                // e.g. laptop slept while the timer stood still: never bill the gap to any app.
                _store.Log($"检测到 {elapsed:0} 秒采样间隔（可能为睡眠或休眠），该时段未计入。");
            }
            if (runningChanged || foregroundChanged || _lastActive)
                _store.SaveUsage();
        }

        bool stateChanged = runningChanged || foregroundChanged || activeChanged;
        _lastActive = active;
        _runningIds = newRunning;
        _foregroundId = newForeground;

        if (active || stateChanged) Updated?.Invoke();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        bool locked = e.Reason switch
        {
            SessionSwitchReason.SessionLock => true,
            SessionSwitchReason.ConsoleDisconnect => true,
            SessionSwitchReason.RemoteDisconnect => true,
            SessionSwitchReason.SessionUnlock => false,
            SessionSwitchReason.ConsoleConnect => false,
            SessionSwitchReason.RemoteConnect => false,
            _ => IsLocked,
        };
        if (e.Reason is not (SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock or
            SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.ConsoleConnect or
            SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.RemoteConnect)) return;

        try
        {
            _timer.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed) return;
                bool wasRecording = IsRecordingNow;
                IsLocked = locked;
                _lastTick = DateTime.Now;
                if (wasRecording != IsRecordingNow)
                {
                    _store.Log(locked ? "会话锁定/断开，暂时停止计时。" : "会话恢复，继续计时。");
                    if (!IsRecordingNow)
                    {
                        _runningIds.Clear();
                        _foregroundId = null;
                    }
                    _store.SaveUsage();
                    Updated?.Invoke();
                }
            }));
        }
        catch { }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        try
        {
            _timer.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed) return;
                _lastTick = DateTime.Now;
                if (e.Mode == PowerModes.Suspend)
                {
                    _runningIds.Clear();
                    _foregroundId = null;
                    _store.SaveUsage();
                    Updated?.Invoke();
                }
            }));
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _store.SaveUsage();
        _display.Dispose();
    }
}
