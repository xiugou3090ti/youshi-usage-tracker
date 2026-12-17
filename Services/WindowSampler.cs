using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace YouShi.Services;

public sealed class WindowSnapshot
{
    /// <summary>Executable file names (with extension) that own a visible, titled app window.</summary>
    public HashSet<string> VisibleExeNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Executable full path for each visible exe name (first seen wins).</summary>
    public Dictionary<string, string> VisibleExePaths { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? ForegroundExeName { get; set; }
}

/// <summary>
/// Lightweight Win32 window sampling. Only visible top-level windows with a title, which are not
/// cloaked and not tool palettes, count as "an app is running". Minimized windows still count.
/// </summary>
public static class WindowSampler
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int nIndex);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const int DwmwaCloaked = 14;

    public static WindowSnapshot Capture()
    {
        var pids = new HashSet<uint>();
        var foregroundHwnd = GetForegroundWindow();

        EnumWindows((hWnd, _) =>
        {
            try
            {
                if (!IsWindowVisible(hWnd)) return true;
                if (GetWindowTextLengthW(hWnd) <= 0) return true;

                long exStyle = GetWindowLongPtrW(hWnd, GwlExStyle).ToInt64();
                if ((exStyle & WsExToolWindow) != 0) return true; // tray flyouts, tool palettes, overlays

                if (DwmGetWindowAttribute(hWnd, DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true; // on another virtual desktop or cloaked UWP frame

                if (GetWindowThreadProcessId(hWnd, out uint pid) != 0 && pid != 0)
                    pids.Add(pid);
            }
            catch
            {
                // A window can disappear while enumerating; ignore that entry.
            }
            return true;
        }, IntPtr.Zero);

        var snapshot = new WindowSnapshot();
        foreach (uint pid in pids)
        {
            string? path = TryGetProcessPath(pid);
            if (string.IsNullOrEmpty(path)) continue;
            string exe = System.IO.Path.GetFileName(path);
            if (string.IsNullOrEmpty(exe)) continue;
            snapshot.VisibleExeNames.Add(exe);
            snapshot.VisibleExePaths.TryAdd(exe, path);
        }

        // A minimized window can remain the OS foreground handle in some desktop sessions.
        // It still owns a visible top-level window (so it keeps running time), but it is not
        // the user's active foreground window and must not receive foreground time.
        if (foregroundHwnd != IntPtr.Zero && IsWindowVisible(foregroundHwnd) && !IsIconic(foregroundHwnd))
        {
            GetWindowThreadProcessId(foregroundHwnd, out uint fgPid);
            if (fgPid != 0)
            {
                string? fgPath = TryGetProcessPath(fgPid);
                if (!string.IsNullOrEmpty(fgPath))
                    snapshot.ForegroundExeName = System.IO.Path.GetFileName(fgPath);
            }
        }

        return snapshot;
    }

    public static string? TryGetProcessPath(uint pid)
    {
        IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            uint size = (uint)buffer.Capacity;
            if (!QueryFullProcessImageNameW(handle, 0, buffer, ref size)) return null;
            return buffer.ToString(0, (int)size);
        }
        catch
        {
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}
