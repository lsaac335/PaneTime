using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ScreenTime;

/// <summary>
/// Lightweight, zero-dependency, privacy-preserving local diagnostic logger with daily rotation.
/// Never throws to callers and never records window titles, URLs, or personal content.
/// </summary>
public static class AppLogger
{
    private const long MaxFileBytes = 2 * 1024 * 1024;
    private const int RetentionDays = 7;
    private static readonly object Sync = new();
    private static string? _logDirectory;

    public static string? LogDirectory
    {
        get { lock (Sync) return _logDirectory; }
    }

    public static void Initialize(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory)) return;
        lock (Sync)
        {
            _logDirectory = Path.Combine(Path.GetFullPath(dataDirectory), "logs");
            try
            {
                Directory.CreateDirectory(_logDirectory);
                PruneOldLogsLocked();
            }
            catch { }
        }
        Info("App", $"Logger initialized (version={AppSettings.CurrentVersion}, pid={Environment.ProcessId}, runtime={Environment.Version})");
    }

    public static void Info(string area, string message) => Write("INFO", area, message, null);
    public static void Warn(string area, string message, Exception? ex = null) => Write("WARN", area, message, ex);
    public static void Error(string area, string message, Exception? ex = null) => Write("ERROR", area, message, ex);

    private static void Write(string level, string area, string message, Exception? ex)
    {
        lock (Sync)
        {
            if (string.IsNullOrEmpty(_logDirectory)) return;
            try
            {
                Directory.CreateDirectory(_logDirectory);
                string date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string file = Path.Combine(_logDirectory, $"screentime-{date}.log");
                if (File.Exists(file) && new FileInfo(file).Length >= MaxFileBytes)
                {
                    string rotated = Path.Combine(_logDirectory, $"screentime-{date}.1.log");
                    if (File.Exists(rotated)) File.Delete(rotated);
                    File.Move(file, rotated);
                }
                var line = new StringBuilder(256);
                line.Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
                    .Append(" [").Append(level).Append("] [").Append(area).Append("] ")
                    .Append(Sanitize(message));
                if (ex != null)
                {
                    line.AppendLine()
                        .Append("  ").Append(ex.GetType().FullName).Append(": ").Append(Sanitize(ex.Message));
                    if (!string.IsNullOrWhiteSpace(ex.StackTrace))
                    {
                        foreach (string frame in ex.StackTrace.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).Take(12))
                            line.AppendLine().Append("    ").Append(frame.Trim());
                    }
                    if (ex.InnerException != null)
                        line.AppendLine().Append("  Inner: ").Append(ex.InnerException.GetType().FullName).Append(": ").Append(Sanitize(ex.InnerException.Message));
                }
                line.AppendLine();
                File.AppendAllText(file, line.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    public static void ExportDiagnosticsZip(string dataDirectory, string destinationZipPath)
    {
        if (string.IsNullOrWhiteSpace(destinationZipPath)) throw new ArgumentException("导出路径不能为空。", nameof(destinationZipPath));
        string? parent = Path.GetDirectoryName(destinationZipPath);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        string tempZip = destinationZipPath + ".tmp";
        if (File.Exists(tempZip)) File.Delete(tempZip);

        using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
        {
            // Never copy raw preferences, status or exception text into a shareable file.
            int errors = 0, warnings = 0;
            string logs = Path.Combine(dataDirectory, "logs");
            if (Directory.Exists(logs))
                foreach (var path in Directory.EnumerateFiles(logs, "screentime-*.log").Take(16))
                    foreach (string line in File.ReadLines(path))
                    {
                        if (line.Contains("[ERROR]")) errors++;
                        else if (line.Contains("[WARN]")) warnings++;
                    }
            var readme = archive.CreateEntry("README-diagnostics.txt", CompressionLevel.Optimal);
            using var writer = new StreamWriter(readme.Open(), new UTF8Encoding(false));
            writer.WriteLine("PaneTime Local Diagnostics Bundle");
            writer.WriteLine($"ExportedAt: {DateTimeOffset.Now:O}");
            writer.WriteLine($"Version: {AppSettings.CurrentVersion}");
            writer.WriteLine($"OS: {Environment.OSVersion}");
            writer.WriteLine($"Runtime: {Environment.Version}");
            writer.WriteLine($"Local log counts: errors={errors}, warnings={warnings}");
        }

        if (File.Exists(destinationZipPath)) File.Replace(tempZip, destinationZipPath, null, ignoreMetadataErrors: true);
        else File.Move(tempZip, destinationZipPath);
    }

    private static void PruneOldLogsLocked()
    {
        if (string.IsNullOrEmpty(_logDirectory) || !Directory.Exists(_logDirectory)) return;
        DateTime cutoff = DateTime.Now.Date.AddDays(-RetentionDays);
        foreach (string path in Directory.EnumerateFiles(_logDirectory, "screentime-*.log"))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.Length < 21) continue;
            string datePart = name.Substring("screentime-".Length, 10);
            if (DateTime.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date < cutoff)
            {
                try { File.Delete(path); } catch { }
            }
        }
    }

    private static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string cleaned = text.Replace("\r", " ").Replace("\n", " ");
        return cleaned.Length > 1000 ? cleaned.Substring(0, 1000) + "..." : cleaned;
    }
}
