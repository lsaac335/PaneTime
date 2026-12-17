using System;
using System.IO;
using System.Threading.Tasks;
using static ScreenTime.LocalizationManager;

namespace ScreenTime;

public sealed partial class AppController
{
    private bool _backingUp;
    private DateTime? _lastBackup;
    private DateTimeOffset _retryAfter;
    public DateTimeOffset? LastSave { get; private set; }
    public DateTimeOffset? ResumeAt => _settings.ResumeAt?.ToLocalTime();
    public bool AutoBackup
    {
        get => _settings.AutoBackup;
        set
        {
            if (AutoBackup == value) return;
            EnsureNoBackup();
            SaveWidgetPreference(() => _settings.AutoBackup = value, () => _settings.AutoBackup = !value);
            _retryAfter = default;
            if (value) { FlushRequired(); ScheduleBackup(); }
        }
    }
    public string BackupStatus => _backingUp ? Pick("正在备份…", "Backing up…")
        : !AutoBackup ? Pick("已关闭，已有副本保留。","Off. Existing copies are kept.")
        : _retryAfter != default ? Pick("备份失败，稍后重试。请检查磁盘空间与权限。","Backup failed. Check storage and permissions. Will retry.")
        : _lastBackup.HasValue ? Pick($"最近备份 {_lastBackup:yyyy-MM-dd}", $"Last backup {_lastBackup:yyyy-MM-dd}")
        : Pick("下次保存时检查备份。","Backup scheduled at next save.");

    private void EnsureNoBackup()
    {
        if (_backingUp) throw new IOException(Pick("本地备份中，请稍后再试。","A local backup is in progress. Try again shortly."));
    }

    private async void ScheduleBackup()
    {
        if (!AutoBackup || _backingUp || _disposed || _retryAfter > DateTimeOffset.UtcNow) return;
        var today = Today;
        if (_lastBackup == today) return;
        var root = DataDirectory;
        _backingUp = true;
        try
        {
            await Task.Run(() => LocalSnapshots.Create(root, today));
            _lastBackup = today;
            _retryAfter = default;
        }
        catch (Exception e)
        {
            _retryAfter = DateTimeOffset.UtcNow.AddMinutes(30);
            AppLogger.Warn("Backup", "Daily local snapshot failed", e);
        }
        finally { _backingUp = false; }
        if (!_disposed) Updated?.Invoke();
    }
}
