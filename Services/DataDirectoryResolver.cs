using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;

namespace YouShi.Services;

/// <summary>
/// Chooses a writable folder for settings and usage data.
/// Portable data next to the exe comes first for this distribution; when the program lives in a
/// read-only location (for example Program Files), the per-user folders are tried instead.
/// </summary>
public static class DataDirectoryResolver
{
    public static string Resolve(string? requestedDirectory, out string notice)
    {
        notice = "";
        if (!string.IsNullOrWhiteSpace(requestedDirectory))
        {
            // An explicit --data-dir / --test-dir must never silently move elsewhere.
            return Path.GetFullPath(requestedDirectory);
        }

        var candidates = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string full = Path.GetFullPath(path);
                if (!candidates.Contains(full, StringComparer.OrdinalIgnoreCase)) candidates.Add(full);
            }
            catch
            {
                // Ignore an unusable environment value and continue with the other locations.
            }
        }

        string localLegacy = "";
        try
        {
            string localRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(localRoot))
            {
                localLegacy = Path.Combine(localRoot, "YouShi");
                // Keep using an existing per-user library from earlier versions.
                if (File.Exists(Path.Combine(localLegacy, "settings.json")) ||
                    File.Exists(Path.Combine(localLegacy, "usage.json")))
                {
                    Add(localLegacy);
                }
            }
        }
        catch
        {
            // Fall through to the portable / other per-user locations.
        }

        try { Add(Path.Combine(AppContext.BaseDirectory, "data")); } catch { }
        Add(localLegacy);
        try { Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YouShi")); } catch { }
        try { Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "YouShiData")); } catch { }

        if (candidates.Count == 0)
        {
            throw new IOException("无法确定用于保存游时数据的位置。");
        }

        var failures = new List<string>();
        foreach (string candidate in candidates)
        {
            string? error = TryPrepareDirectory(candidate);
            if (error == null)
            {
                if (failures.Count > 0)
                {
                    notice = $"首选数据位置不可写（{failures[0]}），已自动改用：{candidate}";
                }
                return candidate;
            }
            failures.Add($"{candidate}：{error}");
        }

        throw new IOException(
            "所有候选数据位置都无法写入。\n" + string.Join("\n", failures) +
            "\n\n请检查这些文件夹的权限，或使用 --data-dir 指定一个可写文件夹。");
    }

    private static string? TryPrepareDirectory(string directory)
    {
        string probe = Path.Combine(directory, ".youshi-write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                stream.WriteByte(0x59);
            }
            // DeleteOnClose normally removes it; be defensive about file systems that keep the name.
            if (File.Exists(probe)) File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or NotSupportedException or SecurityException or ArgumentException)
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch { }
            return ex.Message;
        }
    }
}
