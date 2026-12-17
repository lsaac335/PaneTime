using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using static ScreenTime.LocalizationManager;

namespace ScreenTime;

public partial class MainWindow
{
    private void LocalizeMaintenance()
    {
        LanguageHint.Text = Pick("切换简体中文或 English，实时生效无需重启", "Changes apply immediately.");
        ThemeLabel.Text = Pick("外观主题", "Theme");
        ThemeHint.Text = Pick("跟随 Windows 深浅模式，或手动固定深色/浅色", "Match Windows or choose a fixed theme.");
        TopmostCheck.Content = Pick("完整面板始终置顶", "Always keep dashboard on top");
        WidgetModeCheck.Content = Pick("桌面小组件", "Desktop widget");
        WidgetHint.Text = Pick("在桌面显示极简卡片，不占任务栏；双击打开主面板，右键可锁定或置顶。", "Double-click for the dashboard. Right-click to lock or pin the widget.");
        AutoStartCheck.Content = Pick("开机自启（登录 Windows 后启动）", "Start when I sign in to Windows");
        AutoStartWidgetCheck.Content = Pick("开机自启时显示小组件", "Show widget at sign-in");
        LoginHint.Text = Pick("关闭则仅在系统托盘静默运行，需配合开机自启生效。", "When off, start in the tray. Requires launch at sign-in.");
        AutoRecordCheck.Content = Pick("打开软件自动开始记录", "Start recording on launch");
        HidePanelButton.Content = Pick("隐藏窗口，后台记录", "Hide windows and keep tracking");
        TrackingTitle.Text = Pick("应用计时", "App tracking");
        VisibilityDetectionCheck.Content = Pick("统计多个窗口的可见时间", "Track visible time across windows");
        VisibleHint.Text = Pick("单独统计并排/多屏窗口展示时间，不受空闲过滤影响，不记录画面或标题。", "Includes idle time and overlapping apps. No screenshots or titles.");
        IdleFilterCheck.Content = Pick("从活跃时长中排除空闲", "Exclude idle time from active use");
        IdleBefore.Text = Pick("连续无操作", "After");
        IdleAfter.Text = Pick("后视为空闲", "without input, count as idle");
        MediaDetectionCheck.Content = Pick("播放媒体时保留前台活跃计时", "Count foreground playback as active");
        MediaHint.Text = Pick("仅当系统媒体播放来源与前台应用匹配时补计，不计后台音乐。", "Only when the media source matches the foreground app.");
        GamepadDetectionCheck.Content = Pick("识别手柄输入（按需开启）", "Detect controller input");
        PadHint.Text = Pick("支持 XInput 手柄死区过滤，仅作用于当前前台应用。", "Uses XInput with stick dead zones for the foreground app.");
        BreakReminderCheck.Content = Pick("开启连续活跃久坐 / 护眼提醒", "Enable break reminders");
        BreakBefore.Text = Pick("连续活跃达到", "After");
        BreakAfter.Text = Pick("后通过系统托盘温和提醒", "of activity, send a tray notification");
        BreakHint.Text = Pick("仅发送轻量托盘通知，绝不弹窗打断或强制关闭应用；离开或锁屏 2 分钟后自动重置计时。单应用每日提醒可在任意应用详情页设置。", "Resets after two minutes of inactivity. Set daily reminders from app details.");
        HiddenLabel.Text = Pick("榜单隐藏应用", "Hidden apps");
        ClearHiddenAppsButton.Content = Pick("恢复全部隐藏", "Unhide all");
        RetentionDetailLabel.Text = Pick("明细保留", "Keep details");
        RetentionSummaryLabel.Text = Pick("每日汇总保留", "Keep daily totals");
        foreach (var box in new[] { IdleTimeoutSelector, BreakReminderSelector, DetailRetentionSelector, SummaryRetentionSelector })
            foreach (System.Windows.Controls.ComboBoxItem opt in box.Items)
                opt.Content = (string)opt.Tag == "0" ? Pick("永久保留", "Forever") : opt.Tag +
                    (box == IdleTimeoutSelector || box == BreakReminderSelector ? Pick(" 分钟", " min") : Pick(" 天", " days"));
        foreach (System.Windows.Controls.ComboBoxItem opt in ThemeSelector.Items)
            opt.Content = (string)opt.Tag switch { "system" => Pick("跟随系统", "System"), "light" => Pick("浅色", "Light"), _ => Pick("深色", "Dark") };
        JumpHelpBtn.Content = Pick("帮助与更新", "Help");
        HelpTitle.Text = Pick("隐私、帮助与更新","Privacy, help and updates");
        PrivacyText.Text = Pick(
            "使用记录和设置保存在本机，不收集截图、窗口标题、网页地址或输入内容。隐藏应用只改变展示，排除应用可停止今后的应用计时。完整备份包含应用信息，未加密，请妥善保存。\n\n按 Ctrl+4 查看周报，Ctrl+F 搜索应用。右键托盘图标可定时暂停。关闭面板后仍会记录，按 Ctrl+Q 完全退出。",
            "History and settings stay on your PC. PaneTime does not collect screenshots, window titles, URLs or typed content. Hide affects display only. Exclude stops future app tracking. Full backups contain app data and are not encrypted.\n\nCtrl+4 opens reports. Ctrl+F searches apps. Pause from the tray. Closing the dashboard keeps tracking. Ctrl+Q quits.");
        CheckVersion.Content = Pick("检查更新", "Check for updates");
        OpenRelease.Content = Pick("发布页 ↗", "Releases ↗");
        OpenGuide.Content = Pick("使用说明", "Quick guide");
        VersionStatus.Text = Pick("仅手动检查时访问 GitHub 获取版本号，不发送使用记录或设置。", "Manual checks contact GitHub for version information. No usage data or settings are sent.");
        BackupSchedule.Content = Pick("每天自动备份到本机", "Daily local backup");
        ViewBackups.Content = Pick("查看备份", "View backups");
    }
    private void UpdateMaintenance()
    {
        BackupSchedule.IsChecked = _controller.AutoBackup;
        BackupHint.Text = _controller.BackupStatus + Pick(" 仅保留最近 3 份，清空全部记录时一并删除。"," Keeps three copies. Cleared by Delete All.");
        SaveStatus.Text = _controller.LastSave is DateTimeOffset saved ?
            Pick($"最近保存检查  {saved:HH:mm:ss}", $"Last save check  {saved:HH:mm:ss}") :
            Pick("启动后每 30 秒检查保存。", "Save check every 30 seconds.");
    }
    private void AutoBackup_Changed(object sender, RoutedEventArgs e)
    {
        if (!AcceptSelection) return;
        Safe(() => _controller.AutoBackup = BackupSchedule.IsChecked == true);
        Render();
    }
    private static void Open(string target) => Process.Start(new ProcessStartInfo(target){UseShellExecute=true});
    private void ShowBackups_Click(object sender, RoutedEventArgs e) => Safe(() =>
    {
        var dir = LocalSnapshots.Folder(_controller.DataDirectory);
        if (Directory.Exists(dir)) Open(dir);
        else ShowToast(Pick("暂无自动备份","No automatic backups yet"));
    });
    private void OpenGuide_Click(object sender, RoutedEventArgs e) => Safe(() =>
    {
        if (IsEnglish)
        {
            ThemedDialog.ShowInfo(this,"PaneTime · Quick guide",
                "Active excludes idle time. Foreground includes it. Visible time overlaps across apps. Missing data is not zero.\n\nSet a daily limit in Wellness, or click an app to change its category and privacy rules. Use Data & Backup to migrate using a full ZIP. Restore overwrites matching dates. Keep your own backup on another drive.");
            return;
        }
        var path = Path.Combine(AppContext.BaseDirectory,"使用说明.md");
        if (!File.Exists(path)) throw new FileNotFoundException("缺少使用说明.md，请检查程序目录。");
        var editor = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { UseShellExecute=false };
        editor.ArgumentList.Add(path);
        Process.Start(editor);
    });
    private void OpenRelease_Click(object sender, RoutedEventArgs e) => Safe(() => Open(ReleaseCheck.Releases));
    private async void CheckVersion_Click(object sender, RoutedEventArgs e)
    {
        CheckVersion.IsEnabled = false;
        VersionStatus.Text = Pick("正在查询 GitHub…","Checking GitHub…");
        try
        {
            var version = await ReleaseCheck.Latest();
            VersionStatus.Text = version > Version.Parse(AppSettings.CurrentVersion)
                ? Pick($"发现 v{version}，可前往发布页查看。", $"v{version} available. See Releases.")
                : Pick($"公开版本 v{version}，无需更新。", $"Public version v{version}. No update needed.");
        }
        catch (Exception)
        {
            VersionStatus.Text = Pick("未能获取公开版本，请稍后重试或查看发布页。", "Check failed. Try again later or see Releases.");
        }
        finally { CheckVersion.IsEnabled = true; }
    }
}
