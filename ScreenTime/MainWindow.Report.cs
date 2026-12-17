using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static ScreenTime.LocalizationManager;

namespace ScreenTime;

public partial class MainWindow
{
    private DateTime _reportDate;

    private void RenderReport(DateTime today)
    {
        if (_reportDate == today) return;
        var days = _controller.GetRange(today.AddDays(-14), today.AddDays(-1));
        int goal = _controller.DailyGoalMinutes;
        var report = WeeklyReport.Build(days, goal, _controller.IsAppHidden);
        var week = days.Skip(7).ToArray();
        ReportTitle.Text = Pick("过去七天", "Last seven days");
        GoalEdit.Content = Pick("设置目标", "Set goal");
        ReportCaption.Text = $"{today.AddDays(-7):yyyy.MM.dd}  –  {today.AddDays(-1):MM.dd}    ·    " +
            Pick($"有记录 {report.Days} 天，不含今天", $"{report.Days} days recorded, excluding today");
        WeekTotalLabel.Text = Pick("累计活跃", "Total active");
        WeekAverageLabel.Text = Pick("有记录日均", "Average per recorded day");
        WeekGoalLabel.Text = goal == 0 ? Pick("每日活跃目标","Daily limit") :
            Pick($"未超 {FormatDuration(goal * 60)} 的天数", $"Days within {FormatDuration(goal * 60)}");
        WeekTotal.Text = report.Days == 0 ? "—" : FormatDuration(report.Active);
        WeekAverage.Text = report.Days == 0 ? "—" : FormatDuration(report.Active / report.Days);
        WeekGoal.Text = goal == 0 ? Pick("未设置", "Off") : report.Days == 0 ? "—" : $"{report.WithinGoal} / {report.Days}";
        string delta = FormatDuration(Math.Abs(report.Difference));
        WeeklyTrend.Text = report.PairedDays == 0 ? Pick("暂无上周同期记录","No matching weekdays yet")
            : Pick($"较前一周，{report.PairedDays} 个可比日合计", $"vs prior week · {report.PairedDays} matched days · ") +
            (Math.Abs(report.Difference) < 60 ? Pick("基本持平","steady") :
            report.Difference > 0 ? Pick("多用 ","up ") + delta : Pick("少用 ","down ") + delta);
        ReportChart.MetricLabel = Pick("活跃","Active");
        ReportChart.SetData(week.Select(d=>d.ScreenSeconds).ToArray(), week.Select(d=>d.ForegroundSeconds).ToArray(),
            Enumerable.Range(-7,7).Select(i=>today.AddDays(i).ToString("M/d")).ToArray(),report.Days > 0,
            Pick("记录满一天后，这里会显示趋势","Your first completed day will appear here"));
        ReportChart.SetCoverage(week.Select(d=>d.ObservedSeconds).ToArray(),week.Select(d=>d.UnknownSeconds).ToArray(),
            new bool[7],Enumerable.Repeat(86400d,7).ToArray());
        ReportNote.Text = Pick("亮屏 / 活跃   ·   点击柱条查看当天。日均仅含有记录的日期，目标按当前设置回看。",
            "Screen / Active · Select a day for details. Recorded days only. Current goal applied.");
        ChangesHeading.Text = Pick("活跃时长变化最大的应用","Largest changes in active time");
        ChangeRows.Children.Clear();
        if (report.Changes.Count == 0)
            ChangeRows.Children.Add(new TextBlock { Text = report.PairedDays == 0 ? Pick("有两周同期记录后显示。","Requires matching days.") :
                Pick("没有达到一分钟的变化。","No changes of a minute or more."), Foreground = ThemeManager.GetBrush("Secondary") });
        foreach (var item in report.Changes)
        {
            var row = new DockPanel { Margin = new Thickness(0,4,0,4) };
            var value = new TextBlock { Text = (item.Change > 0 ? "+ " : "− ") + FormatDuration(Math.Abs(item.Change)),
                Foreground = ThemeManager.GetBrush("AccentText"), FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(value,Dock.Right);
            row.Children.Add(value);
            row.Children.Add(new TextBlock { Text = item.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            ChangeRows.Children.Add(row);
        }
        _reportDate = today;
    }

    private void GoalEdit_Click(object sender, RoutedEventArgs e)
    {
        _page = "settings";
        Render();
        SettingsWellnessCard.BringIntoView();
        GoalSelector.Focus();
    }

    private void Goal_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!AcceptSelection || GoalSelector.SelectedIndex < 0) return;
        Safe(() => _controller.DailyGoalMinutes = GoalSelector.SelectedIndex * 30);
        Render();
    }

    private void ResetExcluded_Click(object sender, RoutedEventArgs e)
    {
        if (ThemedDialog.Confirm(this, Pick("恢复应用记录","Resume tracking"),
            Pick("此后将记录全部已排除的应用，过去的记录不变。","Resume recording all excluded apps from now on?"),
            confirmText: Pick("恢复记录","Resume"))) Safe(_controller.ResetExclusions);
    }
}
