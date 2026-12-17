using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace YouShi.Services;

/// <summary>Builds the initial library from Start Menu shortcuts and apps with visible windows.</summary>
public static class AppDiscovery
{
    public static AppSettings CreateFreshSettings()
    {
        // Auto-start is opt-in: nothing is written to the registry until the user turns it on in the app.
        var settings = new AppSettings { AutoStart = false, Paused = false };
        // Candidates come only from this computer's Start Menu and running visible apps.
        // Every discovered app starts disabled; the user explicitly opts in from App Management.
        MergeDiscovered(settings);
        return settings;
    }

    /// <summary>Adds newly discovered candidates (disabled by default), keeping user choices intact.</summary>
    public static int MergeDiscovered(AppSettings settings)
    {
        int added = 0;
        var ids = new HashSet<string>(settings.Apps.Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
        var paths = new HashSet<string>(settings.Apps.Select(a => NormalizePath(a.ExePath)), StringComparer.OrdinalIgnoreCase);

        foreach (TrackedApp candidate in DiscoverCandidates())
        {
            if (ids.Contains(candidate.Id)) continue;
            if (paths.Contains(NormalizePath(candidate.ExePath))) continue;
            candidate.Color = AppPalette.NextColor(settings.Apps);
            candidate.Enabled = false;
            settings.Apps.Add(candidate);
            ids.Add(candidate.Id);
            paths.Add(NormalizePath(candidate.ExePath));
            added++;
        }

        // Refresh stale paths for already tracked apps (e.g. Discord's versioned folder) without touching names.
        foreach (TrackedApp app in settings.Apps)
        {
            if (app.FileExists) continue;
            string? found = null;
            foreach (string dir in StartMenuDirs())
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (string lnk in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories))
                    {
                        string? target = ResolveShortcut(lnk);
                        if (target == null || !File.Exists(target)) continue;
                        if (string.Equals(NormalizeId(target), app.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            found = target;
                            break;
                        }
                    }
                }
                catch { /* ignore inaccessible folders */ }
                if (found != null) break;
            }
            if (found != null) app.ExePath = found;
        }
        return added;
    }

    public static List<TrackedApp> DiscoverCandidates()
    {
        var candidates = new Dictionary<string, TrackedApp>(StringComparer.OrdinalIgnoreCase);
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1) Start Menu shortcuts: friendly display names and reliable install locations.
        foreach (string dir in StartMenuDirs())
        {
            if (!Directory.Exists(dir)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories).OrderBy(p => p.Length).ToList(); }
            catch { continue; }
            foreach (string lnk in files)
            {
                try
                {
                    string rawName = CleanShortcutName(Path.GetFileNameWithoutExtension(lnk));
                    if (string.IsNullOrWhiteSpace(rawName)) continue;
                    string? target = ResolveShortcut(lnk);
                    if (target == null || !File.Exists(target)) continue;
                    if (PathGuard.IsSystemOrNoisePath(target)) continue;
                    if (PathGuard.IsNoisyShortcutName(rawName)) continue;
                    string id = NormalizeId(target);
                    string normalized = NormalizePath(target);
                    if (seenPaths.Contains(normalized) && candidates.ContainsKey(id)) continue;

                    // Skip maintenance/uninstaller binaries that live inside the install folder.
                    if (Path.GetFileName(target).StartsWith("unins", StringComparison.OrdinalIgnoreCase)) continue;

                    if (!candidates.TryGetValue(id, out TrackedApp? existing) || rawName.Length < existing.Name.Length)
                    {
                        candidates[id] = new TrackedApp
                        {
                            Id = id,
                            Name = rawName,
                            ExePath = target,
                            Category = GuessCategory(rawName, target),
                            Enabled = false,
                        };
                    }
                }
                catch { /* skip broken shortcut */ }
            }
        }

        // 2) Apps that are running right now and have a visible window (catches portable / custom installs).
        try
        {
            WindowSnapshot snap = WindowSampler.Capture();
            foreach (var pair in snap.VisibleExePaths)
            {
                string exe = pair.Key;
                string path = pair.Value;
                if (PathGuard.IsSystemOrNoisePath(path)) continue;
                if (string.Equals(exe, "YouShi.exe", StringComparison.OrdinalIgnoreCase)) continue;
                string id = NormalizeId(path);
                if (candidates.ContainsKey(id) || seenPaths.Contains(NormalizePath(path))) continue;
                string name = GetFriendlyName(path);
                if (string.IsNullOrWhiteSpace(name) || name.Length > 40) name = Path.GetFileNameWithoutExtension(path);
                candidates[id] = new TrackedApp
                {
                    Id = id,
                    Name = name,
                    ExePath = path,
                    Category = GuessCategory(name, path),
                    Enabled = false,
                };
                seenPaths.Add(NormalizePath(path));
            }
        }
        catch { /* discovery is best-effort */ }

        return candidates.Values
            .OrderByDescending(a => a.Category == AppCategory.Game)
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static IEnumerable<string> StartMenuDirs()
    {
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
        string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
        if (!string.IsNullOrEmpty(roaming)) yield return Path.Combine(roaming, "Programs");
        if (!string.IsNullOrEmpty(common)) yield return Path.Combine(common, "Programs");
    }

    private static string CleanShortcutName(string name)
    {
        string s = name.Trim();
        foreach (string suffix in new[] { " - 快捷方式", " - Shortcut", "快捷方式", " - " })
        {
            if (s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - suffix.Length).Trim();
        }
        return s;
    }

    private static string? ResolveShortcut(string lnkPath)
    {
        object? shell = null;
        object? link = null;
        try
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            shell = Activator.CreateInstance(shellType);
            if (shell == null) return null;
            dynamic dShell = shell;
            link = dShell.CreateShortcut(lnkPath);
            dynamic dLink = link;
            string target = dLink.TargetPath;
            return string.IsNullOrWhiteSpace(target) ? null : target;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (link != null) { try { Marshal.FinalReleaseComObject(link); } catch { } }
            if (shell != null) { try { Marshal.FinalReleaseComObject(shell); } catch { } }
        }
    }

    public static string GetFriendlyName(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            string desc = (info.FileDescription ?? "").Trim();
            if (string.IsNullOrWhiteSpace(desc)) desc = (info.ProductName ?? "").Trim();
            if (desc.Contains("Windows", StringComparison.OrdinalIgnoreCase) && desc.Contains("Operating System", StringComparison.OrdinalIgnoreCase))
                return Path.GetFileNameWithoutExtension(exePath);
            return desc;
        }
        catch
        {
            return Path.GetFileNameWithoutExtension(exePath);
        }
    }

    public static AppCategory GuessCategory(string name, string path)
    {
        string lowerName = name.ToLowerInvariant();
        string lowerPath = path.ToLowerInvariant();
        if (lowerPath.Contains(@"\steamapps\common\") || lowerPath.Contains(@"\xboxgames\") || lowerPath.Contains(@"\games\") || lowerPath.Contains(@"\game\"))
            return AppCategory.Game;
        string[] gameWords =
        {
            "星布谷地", "petitplanet", "lunar client", "roblox", "counter-strike", "stardew", "terraria",
            "vrchat", "chilloutvr", "r.e.p.o", "repo", "aim lab", "minecraft", "我的世界", "apex legends",
            "genshin", "原神", "崩坏", "绝区零", "鸣潮", "黑神话", "overwatch", "守望先锋", "英雄联盟",
            "league of legends", "valorant", "无畏契约", "永劫无间", "pubg", "grand theft auto", "gta",
            "eft", "escape from tarkov", "helldivers", "deep rock", "no man's sky", "titanfall", "unturned",
            "party animals", "human fall flat", "it takes two", "left 4 dead", "half-life", "tModLoader",
        };
        foreach (string word in gameWords)
            if (lowerName.Contains(word.ToLowerInvariant())) return AppCategory.Game;
        return AppCategory.Daily;
    }

    public static string NormalizeId(string exePath) => Path.GetFileName(exePath).Trim().ToLowerInvariant();
    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(path).TrimEnd('\\'); } catch { return path; }
    }
}
