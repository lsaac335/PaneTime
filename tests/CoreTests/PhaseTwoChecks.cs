using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using ScreenTime;

internal static class PhaseTwoChecks
{
    public static string Run()
    {
        int checks = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("PhaseTwo check failed: " + message);
            checks++;
        }

        string root = Path.Combine(Path.GetTempPath(), "ScreenTime-PhaseTwo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // 1. AppCategoryCatalog classification & overrides
            Check(AppCategoryCatalog.Resolve("exe:1", "Visual Studio Code", null) == "dev", "VS Code categorized as dev");
            Check(AppCategoryCatalog.Resolve("exe:2", "Microsoft Edge", null) == "browser", "Edge categorized as browser");
            Check(AppCategoryCatalog.Resolve("exe:3", "微信", null) == "comm", "WeChat categorized as comm");
            Check(AppCategoryCatalog.Resolve("exe:4", "WPS Office", null) == "work", "WPS categorized as work");
            Check(AppCategoryCatalog.Resolve("exe:5", "Steam", null) == "media", "Steam categorized as media");
            var customMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["exe:2"] = "work" };
            Check(AppCategoryCatalog.Resolve("exe:2", "Microsoft Edge", customMap) == "work", "User category override wins over built-in rule");
            Check(AppCategoryCatalog.GetDisplayName("dev", false) == "开发" && AppCategoryCatalog.GetDisplayName("dev", true) == "Development",
                "Category display names support bilingual zh/en");

            // 2. WellnessReminderService break reminder, cooldown, reset, and per-app daily soft limits
            var wellness = new WellnessReminderService();
            DateTime day1 = new(2026, 12, 9);
            var limits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["exe:game"] = 30 };
            var lowSummary = new DaySummary { Apps = new List<AppUsage> { new() { AppId = "exe:game", Name = "Game", Seconds = 1200 } } };
            var hitSummary = new DaySummary { Apps = new List<AppUsage> { new() { AppId = "exe:game", Name = "Game", Seconds = 1860 } } };

            var early = wellness.Evaluate(2699, true, day1, true, 45, limits, lowSummary, false).ToList();
            Check(early.Count == 0, "No break or limit reminder before threshold");

            var triggered = wellness.Evaluate(1, true, day1, true, 45, limits, hitSummary, false).ToList();
            Check(triggered.Any(n => n.Kind == "break") && triggered.Any(n => n.Kind == "app_limit"),
                "Both break and daily app limit reminders trigger at thresholds");

            var cooled = wellness.Evaluate(60, true, day1, true, 45, limits, hitSummary, false).ToList();
            Check(cooled.Count == 0, "Break cooldown and once-per-day app limit suppress repeated alerts");

            // Inactive for 2 minutes resets break counter
            _ = wellness.Evaluate(120, false, day1, true, 45, limits, lowSummary, false).ToList();
            Check(wellness.ContinuousActiveSeconds == 0, "2 minutes of inactivity resets continuous active break timer");

            // Next day resets per-app limit notification state
            var nextDay = wellness.Evaluate(1, true, day1.AddDays(1), false, 45, limits, hitSummary, true).ToList();
            Check(nextDay.Count == 1 && nextDay[0].Kind == "app_limit" && nextDay[0].Title.Contains("PaneTime"),
                "Next day allows per-app soft limit notification again in selected language");

            // 3. UsageStore 30-day GetRange & custom retention policies (including permanent summary = 0)
            string storeDir = Path.Combine(root, "range-store");
            var store = new UsageStore(storeDir, detailRetentionDays: 30, summaryRetentionDays: 0);
            DateTime today = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, store.TimeZoneId).Date;
            DateTimeOffset oldDay = new DateTimeOffset(today.AddDays(-40).AddHours(10), TimeSpan.Zero);
            DateTimeOffset veryOldDay = new DateTimeOffset(today.AddDays(-400).AddHours(10), TimeSpan.Zero);
            store.Add(new UsageSegment { Start = oldDay, End = oldDay.AddSeconds(120), Seconds = 120, Kind = "app", AppId = "exe:a", AppName = "AppA", ActivityTracked = true });
            store.Add(new UsageSegment { Start = veryOldDay, End = veryOldDay.AddSeconds(90), Seconds = 90, Kind = "app", AppId = "exe:a", AppName = "AppA", ActivityTracked = true });
            DateTimeOffset recentDay = new DateTimeOffset(today.AddDays(-5).AddHours(10), TimeSpan.Zero);
            store.Add(new UsageSegment { Start = recentDay, End = recentDay.AddSeconds(300), Seconds = 300, Kind = "app", AppId = "exe:a", AppName = "AppA", ActivityTracked = true });
            store.Save();
            store.Prune();

            var reloaded = new UsageStore(storeDir, detailRetentionDays: 30, summaryRetentionDays: 0);
            var range30 = reloaded.GetRange(today.AddDays(-29), today);
            Check(range30.Count == 30 && range30.Sum(d => d.ForegroundSeconds) >= 299.9,
                "GetRange returns 30-day summaries accurately");
            Check(!reloaded.GetDay(today.AddDays(-40)).HasHourlyDetails && reloaded.GetDay(today.AddDays(-40)).HasData,
                "Custom 30-day detail retention archives older hourly detail into daily summary");
            Check(reloaded.GetDay(today.AddDays(-400)).HasData,
                "SummaryRetentionDays=0 keeps historical daily summaries permanently");

            // 4. DataBackupService backup & verified safe restore + security checks
            string settingsPath = Path.Combine(storeDir, "settings.json");
            var settings = new AppSettings
            {
                WidgetOpacity = 0.8,
                WidgetCompact = true,
                WidgetMetric = "foreground",
                BreakReminderEnabled = true,
                BreakReminderMinutes = 60,
                DetailRetentionDays = 30,
                SummaryRetentionDays = 0,
                Language = "en-US"
            };
            settings.AppCategoryOverrides["exe:a"] = "dev";
            settings.HiddenAppIds.Add("exe:hidden");
            settings.AppDailyLimitMinutes["exe:a"] = 120;
            settings.Save(settingsPath);

            var loadedSettings = AppSettings.Load(settingsPath);
            Check(Math.Abs(loadedSettings.WidgetOpacity - 0.8) < 0.001 && loadedSettings.WidgetCompact &&
                  loadedSettings.WidgetMetric == "foreground" && loadedSettings.BreakReminderEnabled &&
                  loadedSettings.BreakReminderMinutes == 60 && loadedSettings.DetailRetentionDays == 30 &&
                  loadedSettings.SummaryRetentionDays == 0 && loadedSettings.Language == "en-US" &&
                  loadedSettings.AppCategoryOverrides["exe:a"] == "dev" &&
                  loadedSettings.HiddenAppIds.Contains("exe:hidden") &&
                  loadedSettings.AppDailyLimitMinutes["exe:a"] == 120,
                "Phase 2 AppSettings properties round-trip cleanly");

            string backupZip = Path.Combine(root, "backup.zip");
            var backupResult = DataBackupService.CreateBackupZip(storeDir, backupZip);
            Check(backupResult.DailyFiles >= 3 && backupResult.IncludedSettings && File.Exists(backupZip),
                "CreateBackupZip packages daily files and settings");

            // Modify live data, then restore and confirm pre-restore snapshot + full recovery
            reloaded.DeleteAll();
            Check(!new UsageStore(storeDir).GetDay(today.AddDays(-5)).HasData, "Live data cleared before restore test");

            var restoreResult = DataBackupService.RestoreBackupZip(backupZip, storeDir);
            Check(restoreResult.RestoredFiles >= 5 && Directory.Exists(restoreResult.SafetyBackupDirectory),
                "RestoreBackupZip creates pre-restore safety snapshot and restores files");
            Check(new UsageStore(storeDir, detailRetentionDays: 30, summaryRetentionDays: 0).GetDay(today.AddDays(-5)).ForegroundSeconds >= 299.9,
                "Restored store preserves historical usage totals");

            var a = new DaySummary();
            var b = new DaySummary();
            a.ForegroundHourly[8] = b.ForegroundHourly[8] = 1200;
            a.ObservedHourly[8] = b.ObservedHourly[8] = 3600;
            b.ForegroundHourly[21] = 1800;
            Check(a.TryCompareHours(b, 9, out var active, out var baseline) && active == baseline, "Exclude later hours");
            b.ObservedHourly[8] = 0;
            Check(!a.TryCompareHours(b, 9, out _, out _), "Coverage mismatch");
            Check(!a.TryCompareHours(b, 0, out _, out _), "Midnight");
            var before = File.ReadAllText(settingsPath);
            string broken = Path.Combine(root,"broken.zip");
            File.Copy(backupZip, broken);
            using (var zip = ZipFile.Open(broken, ZipArchiveMode.Update))
            {
                var name = zip.Entries.First(e=>e.FullName.StartsWith("20")).FullName;
                zip.GetEntry(name)!.Delete();
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("{}");
            }
            bool refused = false;
            try { DataBackupService.RestoreBackupZip(broken, storeDir); }
            catch (InvalidDataException) { refused = true; }
            Check(refused && before == File.ReadAllText(settingsPath), "Reject malformed day before commit");
            File.WriteAllText(settingsPath, "{}");
            bool rollback = false;
            try { DataBackupService.RestoreBackupZip(backupZip, storeDir, _ => throw new IOException("injected")); }
            catch (IOException) { rollback = true; }
            Check(rollback && File.ReadAllText(settingsPath) == "{}", "Rollback after live switch failure");
            File.WriteAllText(settingsPath, before);
            var result2 = DataBackupService.RestoreBackupZip(backupZip, storeDir);
            Check(result2.SafetyBackupDirectory != restoreResult.SafetyBackupDirectory, "Unique snapshots");
            string pending = Path.Combine(result2.SafetyBackupDirectory, "pending.txt");
            File.WriteAllText(pending, "settings.json");
            File.WriteAllText(settingsPath, "{}");
            DataBackupService.RecoverInterruptedRestore(storeDir);
            Check(before == File.ReadAllText(settingsPath) && !File.Exists(pending), "Restore after interruption");
            var csv = Path.Combine(root, "private.csv");
            var verified = new UsageStore(storeDir,summaryRetentionDays:0);
            verified.ExportCsv(csv,today.AddDays(-5),today,id=>id=="exe:a");
            Check(!File.ReadAllText(csv).Contains("AppA"), "Hidden app CSV");
            File.WriteAllText(Path.Combine(result2.SafetyBackupDirectory, "keep.txt"), "keep");
            verified.DeleteAll();
            Check(Directory.GetFiles(result2.SafetyBackupDirectory).Length == 1 &&
                File.Exists(Path.Combine(result2.SafetyBackupDirectory, "keep.txt")), "Delete managed copies only");

            var weeks = Enumerable.Range(0,14).Select(_ => new DaySummary()).ToArray();
            var empty = WeeklyReport.Build(weeks,0,_=>false);
            Check(empty.Days == 0 && empty.PairedDays == 0 && empty.Changes.Count == 0, "Empty report");
            weeks[0] = new DaySummary { HasData=true, ForegroundSeconds=1200 };
            weeks[7] = new DaySummary { HasData=true, ForegroundSeconds=1800 };
            weeks[8] = new DaySummary { HasData=true, ForegroundSeconds=3800 };
            weeks[7].Apps.Add(new AppUsage { AppId="secret", Name="Hidden", Seconds=600 });
            weeks[7].Apps.Add(new AppUsage { AppId="public", Name="Visible", Seconds=1200 });
            var weekly = WeeklyReport.Build(weeks,30,id=>id=="secret");
            Check(weekly.Days == 2 && weekly.Active == 5600 && weekly.WithinGoal == 1, "Goal boundary, no missing days counted");
            Check(weekly.PairedDays == 1 && weekly.Difference == 600, "Exclude unpaired dates");
            Check(weekly.Changes.Single().Name == "Visible", "No hidden names in report");
            var policy = new AppSettings { DailyGoalMinutes = 240 };
            policy.ExcludedAppIds.Add("EXE:Secret");
            var prefPath = Path.Combine(root,"policy.json");
            policy.Save(prefPath);
            policy = AppSettings.Load(prefPath);
            Check(policy.DailyGoalMinutes == 240 && policy.ExcludedAppIds.Contains("exe:secret"), "New preferences persist");
            var privacyDir = Path.Combine(root,"privacy");
            var privacyStore = new UsageStore(privacyDir);
            DateTimeOffset sample = DateTime.Today.AddHours(1);
            var part = new UsageSegment { Start = sample, End = sample.AddMinutes(2), Seconds=120, Kind="app", AppId="exe:secret", AppName="Secret" };
            privacyStore.Add(policy.Filter(part));
            privacyStore.AddVisible(policy.Filter(new VisibleInterval(sample,part.End,120,new[] {new VisibleApp("exe:secret","Secret"), new VisibleApp("public","Public")})));
            privacyStore.Save();
            var privateDay = new UsageStore(privacyDir).GetDay(DateTime.Today);
            Check(privateDay.ScreenSeconds == 120 && privateDay.ForegroundSeconds == 0 && privateDay.RawForegroundSeconds == 0, "Private foreground only counts screen");
            Check(privateDay.Apps.Single().AppId == "public" && privateDay.VisibleSeconds == 120, "Other visible apps still tracked");
            Check(Directory.GetFiles(privacyDir,"*.json",SearchOption.AllDirectories).All(f=>!File.ReadAllText(f).Contains("secret",StringComparison.OrdinalIgnoreCase)), "No excluded identity persisted in history");
            policy.ExcludedAppIds.Clear();
            Check(policy.Filter(part).AppName == "Secret", "Resuming tracking restores attribution");

            var schedule = new AppSettings { ResumeAt = DateTimeOffset.UtcNow.AddMinutes(15), AutoBackup = true };
            schedule.Save(prefPath);
            var timed = AppSettings.Load(prefPath);
            timed.PrepareForLaunch();
            Check(timed.AutoBackup && timed.Paused && timed.RecordingEnabled, "Timed pause persists across startup");
            timed.ResumeAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            timed.PrepareForLaunch();
            Check(!timed.Paused && timed.ResumeAt == null, "Elapsed pause resumes");
            timed.AutoRecord = false;
            timed.ResumeAt = DateTimeOffset.UtcNow.AddMinutes(60);
            timed.PrepareForLaunch();
            Check(!timed.RecordingEnabled && timed.ResumeAt == null && timed.Paused, "Do not start if auto record disabled");
            string dailyZip = "";
            for (int i=0; i<5; i++) dailyZip = LocalSnapshots.Create(privacyDir,today.AddDays(i));
            var managed = LocalSnapshots.Folder(privacyDir);
            Check(Directory.GetFiles(managed,"*.zip").Length == 3, "Three snapshots retained");
            var stamp = File.GetLastWriteTimeUtc(dailyZip);
            Check(LocalSnapshots.Create(privacyDir,today.AddDays(4)) == dailyZip && stamp == File.GetLastWriteTimeUtc(dailyZip), "At most once per day");
            var copyDir = Path.Combine(root,"from-auto");
            DataBackupService.RestoreBackupZip(dailyZip,copyDir);
            Check(new UsageStore(copyDir).GetDay(today).ScreenSeconds == 120,"Auto backup restores");
            File.Copy(dailyZip,Path.Combine(managed,"personal.zip"));
            privacyStore.DeleteAll();
            Check(Directory.GetFiles(managed).Single().EndsWith("personal.zip"),"Delete only managed snapshots");
            var installDir = Path.Combine(root,"installed");
            Directory.CreateDirectory(installDir);
            File.WriteAllText(Path.Combine(installDir,"installed.flag"),"");
            Check(DataDirectoryResolver.Resolve(null,installDir,root).Mode == DataDirectoryResolver.StorageMode.LocalAppData, "MSI data outside program");
            Check(DataDirectoryResolver.Resolve(copyDir,installDir,root).DirectoryPath == copyDir,"Explicit override still works");
            string metadata = "{\"tag_name\":\"v1.1.0\",\"draft\":false,\"prerelease\":false}";
            Check(ReleaseCheck.Parse(metadata) == new Version(1,1,0), "Read release version");
            foreach(var invalid in new[] { metadata.Replace("false","true"), metadata.Replace("v1.1.0","malformed") })
            {
                bool rejected = false;
                try { ReleaseCheck.Parse(invalid); } catch(FormatException) { rejected = true; }
                Check(rejected,"Ignore non-stable or invalid version");
            }

            // Reject invalid zip lacking store-meta.json
            string badZip = Path.Combine(root, "bad.zip");
            using (var z = ZipFile.Open(badZip, ZipArchiveMode.Create))
            {
                var entry = z.CreateEntry("../evil.txt");
                using var w = new StreamWriter(entry.Open());
                w.Write("bad");
            }
            bool rejectedBadZip = false;
            try { DataBackupService.RestoreBackupZip(badZip, storeDir); }
            catch (InvalidDataException) { rejectedBadZip = true; }
            Check(rejectedBadZip, "RestoreBackupZip rejects invalid/Zip-Slip archives");

            // 5. LocalizationManager switching
            int langEvents = 0;
            void OnLang() => langEvents++;
            LocalizationManager.LanguageChanged += OnLang;
            try
            {
                LocalizationManager.SetLanguage("en-US");
                Check(LocalizationManager.IsEnglish && LocalizationManager.Get("Nav_Apps") == "Apps" && langEvents == 1,
                    "LocalizationManager switches to English and notifies subscribers");
                LocalizationManager.SetLanguage("zh-CN");
                Check(!LocalizationManager.IsEnglish && LocalizationManager.Get("Nav_Apps") == "应用统计" && langEvents == 2,
                    "LocalizationManager switches back to Simplified Chinese");
            }
            finally { LocalizationManager.LanguageChanged -= OnLang; }

            return $"Phase 2 product checks passed: {checks} assertions (categories, wellness reminders, 30-day range, custom retention, backup/restore, settings, i18n).";
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
