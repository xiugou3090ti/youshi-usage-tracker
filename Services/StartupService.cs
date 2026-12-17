using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace YouShi.Services;

/// <summary>
/// Per-user autostart. HKCU Run is tried first (no admin rights needed); when a security policy
/// denies registry writes, a normal shortcut in the current user's Startup folder is used instead.
/// </summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "YouShi";
    private const string ShortcutFileName = "YouShi.lnk";

    /// <summary>Test copies must never touch the machine's real startup entries.</summary>
    public static bool IntegrationEnabled { get; set; } = true;

    public static string? CurrentExePath => Environment.ProcessPath;

    /// <summary>
    /// Enables or disables login autostart.
    /// <paramref name="usedStartupFolder"/> is true when the registry write was denied and the
    /// per-user Startup folder shortcut was used successfully.
    /// </summary>
    public static bool TrySetEnabled(bool enabled, out bool usedStartupFolder, out string error)
    {
        usedStartupFolder = false;
        error = "";
        if (!IntegrationEnabled)
        {
            error = "测试模式下不会修改系统启动项";
            return false;
        }

        string registryError = "";
        bool registryOk = false;
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                                    ?? Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (key == null)
            {
                registryError = "无法打开启动项注册表";
            }
            else if (enabled)
            {
                string? exe = CurrentExePath;
                if (string.IsNullOrWhiteSpace(exe))
                {
                    error = "找不到程序路径";
                    return false;
                }
                key.SetValue(ValueName, $"\"{exe}\" --minimized", RegistryValueKind.String);
                registryOk = true;
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                registryOk = true;
            }
        }
        catch (Exception ex)
        {
            registryError = ex.Message;
        }

        string shortcutPath = GetShortcutPath();
        if (enabled)
        {
            if (registryOk)
            {
                // One mechanism is enough. Clean up a fallback shortcut from an earlier attempt.
                TryDeleteShortcut(shortcutPath, out _);
                return true;
            }

            string exe = CurrentExePath ?? "";
            if (TryCreateShortcut(shortcutPath, exe, out string shortcutError))
            {
                usedStartupFolder = true;
                return true;
            }

            error = $"注册表启动项不可用（{registryError}）；启动文件夹快捷方式也失败（{shortcutError}）";
            return false;
        }

        // Disable both possible places. A denied registry write is only acceptable if no value exists.
        bool shortcutOk = TryDeleteShortcut(shortcutPath, out string deleteShortcutError);
        bool registryStillRegistered = IsRegistryRegistered();
        if (shortcutOk && !registryStillRegistered)
        {
            return true;
        }

        if (registryStillRegistered)
            error = "无法删除注册表启动项" + (string.IsNullOrEmpty(registryError) ? "（权限不足）" : "（" + registryError + "）");
        if (!shortcutOk)
            error += (error.Length > 0 ? "；" : "") + "无法删除启动文件夹快捷方式（" + deleteShortcutError + "）";
        return false;
    }

    public static bool IsRegistered()
    {
        return IsRegistryRegistered() || HasStartupShortcut();
    }

    private static bool IsRegistryRegistered()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch
        {
            return false;
        }
    }

    private static string GetShortcutPath()
    {
        string startup = "";
        try { startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup); } catch { }
        if (string.IsNullOrWhiteSpace(startup))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            startup = Path.Combine(appData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup");
        }
        return Path.Combine(startup, ShortcutFileName);
    }

    private static bool HasStartupShortcut()
    {
        try { return File.Exists(GetShortcutPath()); } catch { return false; }
    }

    private static bool TryCreateShortcut(string shortcutPath, string exePath, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            error = "找不到程序路径";
            return false;
        }

        object? shell = null;
        object? shortcut = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) { error = "系统不支持 WScript.Shell 快捷方式"; return false; }
            shell = Activator.CreateInstance(shellType);
            if (shell == null) { error = "无法创建快捷方式对象"; return false; }

            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            if (shortcut == null) { error = "无法创建快捷方式"; return false; }
            Type shortcutType = shortcut.GetType();
            void Set(string property, string value) =>
                shortcutType.InvokeMember(property, BindingFlags.SetProperty, null, shortcut, new object[] { value });

            Set("TargetPath", exePath);
            Set("Arguments", "--minimized");
            Set("WorkingDirectory", Path.GetDirectoryName(exePath) ?? "");
            Set("Description", "游时 · 时间账本（开机后在后台记录）");
            Set("IconLocation", exePath + ",0");
            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            return File.Exists(shortcutPath);
        }
        catch (Exception ex)
        {
            error = ex.InnerException?.Message ?? ex.Message;
            return false;
        }
        finally
        {
            if (shortcut != null) { try { Marshal.FinalReleaseComObject(shortcut); } catch { } }
            if (shell != null) { try { Marshal.FinalReleaseComObject(shell); } catch { } }
        }
    }

    private static bool TryDeleteShortcut(string shortcutPath, out string error)
    {
        error = "";
        try
        {
            if (File.Exists(shortcutPath)) File.Delete(shortcutPath);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
