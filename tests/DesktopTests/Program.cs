using System;
using System.IO;
using System.Linq;
using ScreenTime;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--visibility-fixture"))
            {
                VisibilityNativeSelfTests.Fixture(Arg(args, "--visibility-fixture")!);
                return 0;
            }
            if (args.Contains("--restore-self-test"))
            {
                EnsureWpfApplication();
                string root = Path.Combine(Path.GetTempPath(), "ScreenTime-restore-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var source = new UsageStore(Path.Combine(root, "source"), summaryRetentionDays: 0);
                    var oldDate = DateTime.Today.AddDays(-400);
                    var start = new DateTimeOffset(oldDate.AddHours(11));
                    source.Add(new UsageSegment { Start = start, End = start.AddMinutes(5), Seconds = 300,
                        Kind = "app", AppId = "demo", AppName = "Synthetic", ActivityTracked = true });
                    source.Save();
                    source.Prune();
                    var prefs = new AppSettings { IdleTimeoutMinutes = 15, SummaryRetentionDays = 0 };
                    prefs.Save(Path.Combine(source.DataDirectory, "settings.json"));
                    var zip = Path.Combine(root, "backup.zip");
                    DataBackupService.CreateBackupZip(source.DataDirectory, zip);
                    var dest = Path.Combine(root, "target");
                    using (var controller = new AppController(dest, systemThemeReader: () => false))
                    {
                        if (controller.IsRecordingEnabled || controller.WidgetEnabled) throw new Exception("Fresh install should show welcome");
                        controller.RestoreBackup(zip);
                        if (controller.IdleTimeoutMinutes != 15 || controller.GetDay(oldDate).ForegroundSeconds != 300)
                            throw new InvalidDataException("Restore failed");
                    }
                    using var restarted = new AppController(dest, systemThemeReader: () => false);
                    if (restarted.IdleTimeoutMinutes != 15 || restarted.GetDay(oldDate).ForegroundSeconds != 300)
                        throw new InvalidDataException("Restart lost settings or data");
                    return Emit(args, "Restore and restart passed: 5 assertions.");
                }
                finally { TryCleanup(root); }
            }
            if (args.Contains("--theme-self-test"))
            {
                EnsureWpfApplication();
                string root = Path.Combine(Path.GetTempPath(), "ScreenTime-theme-test-" + Guid.NewGuid().ToString("N"));
                try { return Emit(args, SystemThemeSelfTests.Run(root)); }
                finally { TryCleanup(root); }
            }
            if (args.Contains("--sampler-self-test"))
                return Emit(args, TrackingServiceSelfTests.Run());
            if (args.Contains("--media-self-test"))
                return Emit(args, MediaSessionSelfTests.Run());
            if (args.Contains("--visibility-native-test"))
            {
                string root = Path.Combine(Path.GetTempPath(), "ScreenTime-visibility-native-" + Guid.NewGuid().ToString("N"));
                try { return Emit(args, VisibilityNativeSelfTests.Run(root)); }
                finally { TryCleanup(root); }
            }
            if (args.Contains("--resource-probe"))
                return Emit(args, ResourceProbe.Run(Arg(args, "--resource-probe") == "on"));

            // Default: run non-interactive desktop integration checks.
            if (AppSettings.CurrentVersion != "1.0.0")
                throw new InvalidOperationException("Unexpected CurrentVersion: " + AppSettings.CurrentVersion);
            if (typeof(AppController).Assembly.GetType("ScreenTime.CoreSelfTests") != null)
                throw new InvalidOperationException("Production assembly must not contain self-test types.");
            if (AutoStartManager.ClassifyCommand(null, "\"C:\\App\\ScreenTime.exe\" --tray") != AutoStartManager.RegistrationState.Disabled ||
                AutoStartManager.ClassifyCommand("\"C:\\App\\ScreenTime.exe\" --tray", "\"C:\\App\\ScreenTime.exe\" --tray") != AutoStartManager.RegistrationState.EnabledCurrentPath ||
                AutoStartManager.ClassifyCommand("\"D:\\Old\\ScreenTime.exe\" --tray", "\"C:\\App\\ScreenTime.exe\" --tray") != AutoStartManager.RegistrationState.EnabledOtherPath)
                throw new InvalidOperationException("AutoStartManager.ClassifyCommand failed.");
            Console.WriteLine("Desktop production packaging & auto-start checks passed: 5 assertions.");

            string themeRoot = Path.Combine(Path.GetTempPath(), "ScreenTime-theme-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                EnsureWpfApplication();
                Console.WriteLine(TrackingServiceSelfTests.Run());
                Console.WriteLine(SystemThemeSelfTests.Run(themeRoot));
            }
            finally { TryCleanup(themeRoot); }
            return 0;
        }
        catch (Exception ex)
        {
            string? output = Arg(args, "--test-output");
            if (!string.IsNullOrEmpty(output)) File.WriteAllText(output, ex.ToString());
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void EnsureWpfApplication()
    {
        if (System.Windows.Application.Current == null)
            _ = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
    }

    private static int Emit(string[] args, string text)
    {
        string? output = Arg(args, "--test-output");
        if (!string.IsNullOrEmpty(output)) File.WriteAllText(output, text);
        Console.WriteLine(text);
        return 0;
    }

    private static string? Arg(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static void TryCleanup(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
