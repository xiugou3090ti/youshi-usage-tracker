using System;
using System.Collections.Generic;
using System.IO;

namespace YouShi.Services;

/// <summary>Filters system executables, helpers and developer junk out of automatic discovery.</summary>
public static class PathGuard
{
    private static readonly string[] SystemPathFragments =
    {
        @"\windows\system32\", @"\windows\syswow64\", @"\windows\winsxs\", @"\windows\servicing\",
        @"\windows\systemapps\", @"\windowsapps\", @"\common files\", @"\windows defender\",
        @"\windows nt\", @"\edgewebview\", @"\nvidia corporation\", @"\intel\",
        @"\realtek\", @"\microsoft\edgeupdate\", @"\microsoft\edgecore\", @"\mozilla maintenance service\",
        @"\$recycle.bin\", @"\system volume information\", @"\windows\appreadiness\",
    };

    private static readonly HashSet<string> SystemExeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "applicationframehost.exe", "systemsettings.exe", "shellexperiencehost.exe", "searchhost.exe",
        "startmenuexperiencehost.exe", "textinputhost.exe", "lockapp.exe", "widgets.exe", "widgetservice.exe",
        "explorer.exe", "taskmgr.exe", "mmc.exe", "youShi.exe", "searchapp.exe", "runtimebroker.exe",
        "msedgewebview2.exe", "backgroundtaskhost.exe", "dllhost.exe", "conhost.exe", "sihost.exe",
        "ctfmon.exe", "smartscreen.exe", "securityhealthsystray.exe", "gamebar.exe", "gamebarftserver.exe",
        "xboxgamebarwidgets.exe", "xboxgamebar.exe", "nvidia share.exe", "nvidia overlay.exe",
        "msiexec.exe", "wscript.exe", "cscript.exe", "powershell.exe", "pwsh.exe", "cmd.exe",
        "regsvr32.exe", "rundll32.exe", "msedge.exe_", "spoolsv.exe", "taskhostw.exe", "dwm.exe",
        "searchindexer.exe", "securityhealthservice.exe", "wmiprvse.exe",
    };

    private static readonly string[] NoiseNameFragments =
    {
        "uninstall", "unins", "卸载", "更新", "update", "updater", "setup", "installer", "install",
        "readme", "read me", "license", "许可", "帮助", "help", "官网", "website", "文档", "manual",
        "crash", "report", "错误", "诊断", "repair", "修复", "cleaner", "清理", "driver", "驱动",
        "nvidia", "geforce", "realtek", "intel", "amd software", "armoury", "msi center", "asus",
        "lenovo", "dragon center", "redragon", "razer", "logitech", "lghub", "corsair", "steelseries",
        "hyperx", "winstep", "nexus", "eweadn", "spacedesk", "pico", "vrchat creator", "vrcsdk",
        "vrc osc", "vrcx", "vrct", "vrcls", "alcom", "unity", "tuanjie", "visual studio", "vs code",
        "python", "idle", "node.js", "command", "developer", "sdk", "toolkit", "工具箱", "帧数", "游戏加加",
        "北通", "墨将", "小米", "pico", "串流", "remote", "todesk", "向日葵", "frp", "clash", "vpn",
        "iKuuu", "加速器", "wegame", "tap tap", "taptap", "wallpaper", "wallpaper engine", "bing",
        "accessibility", "administrative", "系统", "回收站", "控制面板", "记事本", "计算器", "画图",
        "截图工具", "clock", "camera", "photos", "media player", "xbox", "solitaire", "纸牌",
        "feedback hub", "get help", "tips", "weather", "地图", "邮件", "日历", "人脉", "待办",
    };

    public static bool IsSystemOrNoisePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        string full;
        try { full = Path.GetFullPath(path); } catch { return true; }
        string lower = full.ToLowerInvariant();
        if (!lower.EndsWith(".exe", StringComparison.Ordinal)) return true;
        foreach (string fragment in SystemPathFragments)
            if (lower.Contains(fragment)) return true;
        if (lower.Contains(@"\program files\windows") || lower.Contains(@"\program files (x86)\windows")) return true;
        string? root = Path.GetPathRoot(full);
        if (string.Equals(root + "Windows", Path.GetDirectoryName(full), StringComparison.OrdinalIgnoreCase)) return true;
        string exe = Path.GetFileName(full);
        if (SystemExeNames.Contains(exe)) return true;
        if (exe.StartsWith("unins", StringComparison.OrdinalIgnoreCase)) return true;
        if (exe.StartsWith("vcredist", StringComparison.OrdinalIgnoreCase)) return true;
        if (exe.StartsWith("dxsetup", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static bool IsNoisyShortcutName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return true;
        string lower = name.Trim().ToLowerInvariant();
        if (lower.Length <= 1) return true;
        foreach (string fragment in NoiseNameFragments)
            if (lower.Contains(fragment.ToLowerInvariant())) return true;
        return false;
    }
}
