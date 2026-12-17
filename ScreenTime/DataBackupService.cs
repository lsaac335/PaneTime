using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace ScreenTime;

/// <summary>
/// One-click local backup and verified safe restore for ScreenTime data directories.
/// Protects against Zip Slip and snapshots existing data before replacing anything.
/// </summary>
public static class DataBackupService
{
    public sealed record BackupResult(int DailyFiles, int VisibilityFiles, bool IncludedSettings);
    public sealed record RestoreResult(int RestoredFiles, string SafetyBackupDirectory);

    public static BackupResult CreateBackupZip(string dataDirectory, string destinationZipPath)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory) || !Directory.Exists(dataDirectory))
            throw new DirectoryNotFoundException("数据目录不存在。");
        if (string.IsNullOrWhiteSpace(destinationZipPath))
            throw new ArgumentException("备份文件路径不能为空。", nameof(destinationZipPath));

        string? parent = Path.GetDirectoryName(destinationZipPath);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        string tempZip = destinationZipPath + ".tmp";
        if (File.Exists(tempZip)) File.Delete(tempZip);

        int dailyCount = 0;
        int visibilityCount = 0;
        bool includedSettings = false;

        using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
        {
            string metaPath = Path.Combine(dataDirectory, "store-meta.json");
            if (File.Exists(metaPath))
                archive.CreateEntryFromFile(metaPath, "store-meta.json", CompressionLevel.Optimal);

            string settingsPath = Path.Combine(dataDirectory, "settings.json");
            if (File.Exists(settingsPath))
            {
                archive.CreateEntryFromFile(settingsPath, "settings.json", CompressionLevel.Optimal);
                includedSettings = true;
            }

            foreach (string file in Directory.EnumerateFiles(dataDirectory, "????-??-??.json", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(file);
                if (!IsDateJsonFile(name)) continue;
                archive.CreateEntryFromFile(file, name, CompressionLevel.Optimal);
                dailyCount++;
            }

            string visDir = Path.Combine(dataDirectory, "visibility");
            if (Directory.Exists(visDir))
            {
                foreach (string file in Directory.EnumerateFiles(visDir, "????-??-??.json", SearchOption.TopDirectoryOnly))
                {
                    string name = Path.GetFileName(file);
                    if (!IsDateJsonFile(name)) continue;
                    archive.CreateEntryFromFile(file, "visibility/" + name, CompressionLevel.Optimal);
                    visibilityCount++;
                }
            }

            var manifest = archive.CreateEntry("backup-manifest.json", CompressionLevel.Optimal);
            using var stream = manifest.Open();
            JsonSerializer.Serialize(stream, new
            {
                FormatVersion = 1,
                AppVersion = AppSettings.CurrentVersion,
                CreatedAt = DateTimeOffset.Now,
                DailyFiles = dailyCount,
                VisibilityFiles = visibilityCount,
                IncludedSettings = includedSettings
            }, new JsonSerializerOptions { WriteIndented = true });
        }

        if (File.Exists(destinationZipPath)) File.Replace(tempZip, destinationZipPath, null, ignoreMetadataErrors: true);
        else File.Move(tempZip, destinationZipPath);

        return new BackupResult(dailyCount, visibilityCount, includedSettings);
    }

    public static string Preview(string path, string root)
    {
        using var archive = ZipFile.OpenRead(path);
        var days = archive.Entries.Select(x => x.FullName).Where(IsDateJsonFile).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        int conflicts = days.Count(k => File.Exists(Path.Combine(root,k)));
        string range = days.Length == 0 ? "" : days[0][..10] + " – " + days[^1][..10] + "\n";
        return range + LocalizationManager.Pick($"共 {days.Length} 天，其中 {conflicts} 天已有记录。",
            $"{days.Length} days, {conflicts} existing dates.");
    }

    public static RestoreResult RestoreBackupZip(string sourceZipPath, string dataDirectory)
    {
        return RestoreBackupZip(sourceZipPath, dataDirectory, null);
    }

    internal static RestoreResult RestoreBackupZip(string sourceZipPath, string dataDirectory, Action<AppSettings>? validateLive)
    {
        string root = Path.GetFullPath(dataDirectory);
        Directory.CreateDirectory(root);
        RecoverInterruptedRestore(root);
        using var zip = ZipFile.OpenRead(sourceZipPath);
        var entries = zip.Entries;
        if (entries.Count > 50000 || entries.Any(e => e.Length > 64L * 1024 * 1024) ||
            entries.Sum(e => e.Length) > 4L * 1024 * 1024 * 1024)
            throw new InvalidDataException("备份超出容量限制。");
        var names = entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count != entries.Count || !names.Contains("store-meta.json") ||
            entries.Any(e => e.FullName != "backup-manifest.json" && !IsAllowedRestoreEntry(e.FullName)))
            throw new InvalidDataException("备份目录无效或含重复条目。");
        var manifest = zip.GetEntry("backup-manifest.json") ?? throw new InvalidDataException("缺少备份清单。");
        using (var input = manifest.Open())
        using (var doc = JsonDocument.Parse(input))
        {
            var m = doc.RootElement;
            if (m.GetProperty("FormatVersion").GetInt32() != 1 ||
                m.GetProperty("DailyFiles").GetInt32() != names.Count(IsDateJsonFile) ||
                m.GetProperty("VisibilityFiles").GetInt32() != names.Count(n => n.StartsWith("visibility/")) ||
                m.GetProperty("IncludedSettings").GetBoolean() != names.Contains("settings.json"))
                throw new InvalidDataException("备份清单不匹配。");
        }
        names.Remove("backup-manifest.json");
        string stage = Path.Combine(root, "restore-stage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(stage, "visibility"));
        try
        {
            foreach (var entry in entries.Where(e => names.Contains(e.FullName)))
            {
                using var input = entry.Open();
                using var output = File.Create(Path.Combine(stage, entry.FullName));
                input.CopyTo(output);
                if (output.Length != entry.Length) throw new InvalidDataException("备份条目不完整。");
            }
            // Validate each day with the production reader, with expiry disabled in staging.
            var check = new UsageStore(stage, false, 365, 0, pruneOnOpen: false);
            var settingsFile = Path.Combine(stage, "settings.json");
            var current = AppSettings.Load(Path.Combine(root, "settings.json"));
            var prefs = File.Exists(settingsFile) ? AppSettings.Load(settingsFile) : current;
            // Backup scheduling and pending pauses are local device choices.
            prefs.AutoBackup = current.AutoBackup;
            prefs.ResumeAt = current.ResumeAt;
            prefs.DetailRetentionDays = Math.Max(prefs.DetailRetentionDays, current.DetailRetentionDays);
            prefs.SummaryRetentionDays = prefs.SummaryRetentionDays == 0 || current.SummaryRetentionDays == 0
                ? 0 : Math.Max(prefs.SummaryRetentionDays, current.SummaryRetentionDays);
            var today = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, check.TimeZoneId).Date;
            foreach (var key in names.Select(Path.GetFileName).Where(k => k != null && IsDateJsonFile(k)).Distinct())
            {
                var date = DateTime.ParseExact(key!.Substring(0,10), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var day = check.GetDay(date);
                check.TrimCache(1);
                int age = (today - date).Days;
                if (age >= prefs.SummaryRetentionDays) prefs.SummaryRetentionDays = 0;
                if (age >= prefs.DetailRetentionDays && day.HasHourlyDetails && day.HasData)
                    prefs.DetailRetentionDays = age < 90 ? 90 : age < 180 ? 180 : 365;
            }
            if (File.Exists(Path.Combine(root, "store-meta.json")))
            {
                using var meta = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "store-meta.json")));
                string? zone = meta.RootElement.GetProperty("TimeZoneId").GetString();
                if (zone != check.TimeZoneId && Directory.EnumerateFiles(root, "????-??-??.json").Any())
                    throw new InvalidDataException("备份与本地记录时区不一致，无法安全合并。可在空数据目录恢复。");
            }
            prefs.Save(settingsFile);
            names.Add("settings.json");
            string snapshot = Path.Combine(root, "pre-restore-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(snapshot, "visibility"));
            foreach (var name in names)
                CopyIfExists(Path.Combine(root, name), Path.Combine(snapshot, name));
            string marker = Path.Combine(snapshot, "pending.txt");
            AtomicFile.WriteAllText(marker, string.Join("\n", names));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "visibility"));
                foreach (var name in names)
                    File.Move(Path.Combine(stage, name), Path.Combine(root, name), true);
                validateLive?.Invoke(prefs);
                File.Delete(marker);
            }
            catch
            {
                RecoverInterruptedRestore(root);
                throw;
            }
            return new RestoreResult(names.Count, snapshot);
        }
        finally
        {
            try { Directory.Delete(stage, true); }
            catch (Exception e) { AppLogger.Warn("Restore", "Temporary directory cleanup failed", e); }
        }
    }

    private static bool Snapshot(string path) =>
        System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path), @"^pre-restore-[0-9]{14}(-[0-9a-f]{32})?$") &&
        !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    internal static void RecoverInterruptedRestore(string root)
    {
        foreach (string folder in Directory.EnumerateDirectories(root, "pre-restore-*-*").Where(Snapshot))
        {
            string marker = Path.Combine(folder, "pending.txt");
            if (!File.Exists(marker)) continue;
            foreach (var name in File.ReadLines(marker))
            {
                if (!IsAllowedRestoreEntry(name)) throw new InvalidDataException("恢复清单损坏。");
                var original = Path.Combine(folder, name);
                var target = Path.Combine(root, name);
                if (File.Exists(original)) File.Copy(original, target, true);
                else File.Delete(target);
            }
            File.Delete(marker);
        }
    }

    // Never recursively erase user folders, exported archives, or unrelated files.
    internal static void ClearManagedCopies(string root)
    {
        LocalSnapshots.Clear(root);
        foreach (var folder in Directory.EnumerateDirectories(root, "pre-restore-*").Where(Snapshot)
            .Concat(Directory.EnumerateDirectories(root, "restore-stage-*").Where(d =>
                System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(d), @"^restore-stage-[0-9a-f]{32}$") &&
                !File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint))).Append(root))
        {
            if (File.Exists(Path.Combine(folder, "pending.txt")) && folder != root)
                throw new IOException("恢复尚未完成，请重启软件后重试。");
            foreach (var dir in new[] { Path.Combine(folder,"visibility"), folder })
            {
                if (!Directory.Exists(dir) || File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) continue;
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    string name = Path.GetFileName(file);
                    if ((folder != root && IsAllowedRestoreEntry(name)) ||
                        (name.Length > 15 && IsDateJsonFile(name.Substring(0,15)) &&
                         System.Text.RegularExpressions.Regex.IsMatch(name.Substring(15), @"^\.corrupt\.[0-9]{14}(\.[0-9]+)?$")))
                        File.Delete(file);
                }
                if (folder != root && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
            }
        }
    }

    private static bool IsAllowedRestoreEntry(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Contains("..") || fullName.Contains('\\') || fullName.StartsWith("/") || fullName.StartsWith("\\"))
            return false;
        string normalized = fullName.Replace('\\', '/');
        if (normalized.Equals("store-meta.json", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("settings.json", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!normalized.Contains('/')) return IsDateJsonFile(normalized);
        if (normalized.StartsWith("visibility/", StringComparison.OrdinalIgnoreCase))
        {
            string rest = normalized.Substring("visibility/".Length);
            return !rest.Contains('/') && IsDateJsonFile(rest);
        }
        return false;
    }

    private static bool IsDateJsonFile(string name)
    {
        if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || name.Length != 15) return false;
        return DateTime.TryParseExact(name.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private static void CopyIfExists(string source, string destination)
    {
        if (File.Exists(source)) File.Copy(source, destination, overwrite: true);
    }
}
