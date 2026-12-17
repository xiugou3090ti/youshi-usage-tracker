using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace YouShi.Services;

/// <summary>
/// Listens for Windows' console display power notifications. A hidden top-level message window
/// is used because display power broadcasts are only delivered to top-level windows.
/// </summary>
public sealed class DisplayStateMonitor : IDisposable
{
    private const int WmPowerBroadcast = 0x0218;
    private const int PbtPowerSettingChange = 0x8013;
#if DEBUG
    internal const int WmPowerBroadcastForTests = WmPowerBroadcast;
    internal const int PbtPowerSettingChangeForTests = PbtPowerSettingChange;
#endif
    private static readonly Guid ConsoleDisplayState =
        new("6FE69556-704A-47A0-8F24-C28D936FDA47");

    private HwndSource? _source;
    private IntPtr _registration;
    private bool _disposed;

    /// <summary>True when Windows accepted the power-setting registration.</summary>
    public bool IsSupported { get; private set; }

    /// <summary>False only when Windows explicitly reports display off. Dimmed counts as lit.</summary>
    public bool IsOn { get; private set; } = true;

    /// <summary>True after Windows has delivered at least one display-state notification.</summary>
    public bool HasReceivedState { get; private set; }

#if DEBUG
    internal IntPtr WindowHandleForTests => _source?.Handle ?? IntPtr.Zero;
#endif

    public event Action<bool>? StateChanged;

    public DisplayStateMonitor(Action<string>? log = null)
    {
        try
        {
            var parameters = new HwndSourceParameters("YouShiDisplayPowerMonitor")
            {
                Width = 0,
                Height = 0,
                WindowStyle = unchecked((int)0x80000000), // WS_POPUP, deliberately not visible
            };
            _source = new HwndSource(parameters);
            _source.AddHook(WndProc);
            Guid displayStateGuid = ConsoleDisplayState;
            _registration = RegisterPowerSettingNotification(
                _source.Handle, ref displayStateGuid, 0);
            if (_registration == IntPtr.Zero)
            {
                log?.Invoke("RegisterPowerSettingNotification 失败，错误码 " + Marshal.GetLastWin32Error());
                return;
            }
            IsSupported = true;
        }
        catch (Exception ex)
        {
            log?.Invoke("无法监听显示器电源状态：" + ex.Message);
            _registration = IntPtr.Zero;
        }
    }

    internal void HandlePowerSetting(IntPtr lParam)
    {
        if (lParam == IntPtr.Zero) return;
        PowerBroadcastSetting setting = Marshal.PtrToStructure<PowerBroadcastSetting>(lParam);
        if (setting.PowerSetting != ConsoleDisplayState || setting.DataLength < sizeof(uint)) return;

        bool on = setting.Data != 0; // 0 = off; 1 = on; 2 = dimmed (still consuming screen time)
        bool changed = !HasReceivedState || IsOn != on;
        HasReceivedState = true;
        IsOn = on;
        if (changed)
        {
            try { StateChanged?.Invoke(on); }
            catch { /* tracking must never be interrupted by a subscriber */ }
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmPowerBroadcast && wParam.ToInt64() == PbtPowerSettingChange)
            HandlePowerSetting(lParam);
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_registration != IntPtr.Zero)
        {
            UnregisterPowerSettingNotification(_registration);
            _registration = IntPtr.Zero;
        }
        if (_source != null)
        {
            _source.RemoveHook(WndProc);
            _source.Dispose();
            _source = null;
        }
        IsSupported = false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerBroadcastSetting
    {
        public Guid PowerSetting;
        public uint DataLength;
        public uint Data;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(
        IntPtr hRecipient, ref Guid powerSettingGuid, int flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);
}
