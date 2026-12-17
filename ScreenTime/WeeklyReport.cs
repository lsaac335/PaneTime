using System;
using System.Collections.Generic;
using System.Linq;

namespace ScreenTime;

internal sealed record WeeklyReport(int Days, double Active, int WithinGoal, int PairedDays,
    double Difference, List<(string Name, double Change)> Changes)
{
    // Input is ordered from D-14 through D-1. Compare matching weekdays only.
    public static WeeklyReport Build(IReadOnlyList<DaySummary> days, int minutes, Func<string,bool> hidden)
    {
        if (days.Count != 14) throw new ArgumentException(nameof(days));
        int valid = 0, pairs = 0, goal = 0;
        double active = 0, difference = 0;
        var changes = new Dictionary<string,(string Name,double Change)>(StringComparer.OrdinalIgnoreCase);
        void Accumulate(DaySummary day, int sign)
        {
            foreach (var app in day.Apps)
            {
                if (hidden(app.AppId)) continue;
                changes.TryGetValue(app.AppId, out var old);
                changes[app.AppId] = (app.Name, old.Change + sign * app.Seconds);
            }
        }
        for (int i = 7; i < 14; ++i)
        {
            var day = days[i];
            if (!day.HasData) continue;
            valid++;
            active += day.ForegroundSeconds;
            if (minutes > 0 && day.ForegroundSeconds <= minutes * 60d) goal++;
            var previous = days[i - 7];
            if (!previous.HasData || day.HasLegacyActivity != previous.HasLegacyActivity) continue;
            pairs++;
            difference += day.ForegroundSeconds - previous.ForegroundSeconds;
            Accumulate(previous,-1);
            Accumulate(day,1);
        }
        return new WeeklyReport(valid,active,goal,pairs,difference,changes.Values
            .Where(x => Math.Abs(x.Change) >= 60).OrderByDescending(x => Math.Abs(x.Change)).Take(3).ToList());
    }
}
