using StreakUp.Core;

namespace StreakUp.App.ViewModels;

/// <summary>
/// Demo history, loaded on request from Settings. Shaped to show every streak state:
/// rain days earned and spent, a day that broke a streak, and an open "today".
/// </summary>
internal static class SampleData
{
    public static (List<Habit> Habits, CompletionLog Log) Create(DateOnly today, bool farmTeam = false)
    {
        var start = today.AddDays(-45);
        var habits = farmTeam
            ? new List<Habit>
            {
                new(Guid.NewGuid(), "Visit the farm", WeekDays.EveryDay, start, DurationMinutes: 60, ReminderTime: new TimeOnly(6, 30)),
                new(Guid.NewGuid(), "Check irrigation lines", WeekDays.EveryDay, start, DurationMinutes: 20),
                new(Guid.NewGuid(), "Scout for pests", WeekDays.EveryDay, start, DurationMinutes: 15),
                new(Guid.NewGuid(), "Record harvest & sales", WeekDays.Weekdays, start, DurationMinutes: 10),
                new(Guid.NewGuid(), "Answer WhatsApp orders", WeekDays.EveryDay, start, DurationMinutes: 30, GoalDays: 66),
            }
            : new List<Habit>
            {
                new(Guid.NewGuid(), "Morning run", WeekDays.EveryDay, start, DurationMinutes: 20, ReminderTime: new TimeOnly(6, 30)),
                new(Guid.NewGuid(), "Read", WeekDays.EveryDay, start, DurationMinutes: 30, GoalDays: 66, ReminderTime: new TimeOnly(21, 0)),
                new(Guid.NewGuid(), "Drink water", WeekDays.EveryDay, start),
                new(Guid.NewGuid(), "Thesis", WeekDays.Weekdays, start, DurationMinutes: 120),
                new(Guid.NewGuid(), "Plan tomorrow", WeekDays.EveryDay, start, DurationMinutes: 10, GoalDays: 30),
            };

        // Three days off in a row: two are covered by earned rain days, the third breaks the streak.
        // One later day off is covered by a rain day earned since.
        HashSet<DateOnly> daysOff = [today.AddDays(-29), today.AddDays(-28), today.AddDays(-27), today.AddDays(-10)];

        var log = new CompletionLog();
        for (var d = start; d < today; d = d.AddDays(1))
        {
            if (daysOff.Contains(d)) continue;
            foreach (var habit in habits.Where(h => h.IsScheduledOn(d))) log.Set(habit.Id, d, true);
        }

        foreach (var habit in habits.Where(h => h.IsScheduledOn(today)).Take(3))
        {
            log.Set(habit.Id, today, true);
        }

        return (habits, log);
    }
}
