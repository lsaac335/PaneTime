using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ScreenTime;

// Only scheduled files in the dedicated directory are rotated. Exports belong to the user.
internal static class LocalSnapshots
{
    internal static string Folder(string root)
    {
        var folder = Path.Combine(root, "auto-backups");
        if (Directory.Exists(folder) && File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("自动备份目录不能是链接。");
        return folder;
    }

    private static IEnumerable<string> Files(string directory)
    {
        if (!Directory.Exists(directory)) yield break;
        foreach (var file in Directory.EnumerateFiles(directory, "PaneTime-auto-*.zip"))
        {
            if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "'PaneTime-auto-'yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) yield return file;
        }
    }

    internal static void Clear(string root)
    {
        var dir = Folder(root);
        foreach (var file in Files(dir)) File.Delete(file);
        CleanTemporary(dir);
    }

    private static void CleanTemporary(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var temp in Directory.EnumerateFiles(dir,"PaneTime-auto-*.zip.tmp"))
            if (DateTime.TryParseExact(Path.GetFileName(temp), "'PaneTime-auto-'yyyy-MM-dd'.zip.tmp'",
                CultureInfo.InvariantCulture,DateTimeStyles.None,out _)) File.Delete(temp);
    }

    internal static string Create(string root, DateTime date)
    {
        var dir = Folder(root);
        Directory.CreateDirectory(dir);
        CleanTemporary(dir);
        string path = Path.Combine(dir, "PaneTime-auto-" + date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture) + ".zip");
        if (!File.Exists(path))
        {
            try { DataBackupService.CreateBackupZip(root,path); }
            finally { File.Delete(path + ".tmp"); }
        }
        foreach (var old in Files(dir).Where(x => x != path).OrderByDescending(x=>x,StringComparer.Ordinal).Skip(2))
            File.Delete(old);
        return path;
    }
}
