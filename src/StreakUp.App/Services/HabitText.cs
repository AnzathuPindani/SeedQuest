using System.Globalization;
using StreakUp.Core;

namespace StreakUp.App.Services;

/// <summary>Human-friendly text for habit settings.</summary>
public static class HabitText
{
    private static readonly (WeekDays Day, string Short)[] Days =
    [
        (WeekDays.Monday, "Mon"), (WeekDays.Tuesday, "Tue"), (WeekDays.Wednesday, "Wed"),
        (WeekDays.Thursday, "Thu"), (WeekDays.Friday, "Fri"), (WeekDays.Saturday, "Sat"), (WeekDays.Sunday, "Sun"),
    ];

    public static string Schedule(WeekDays schedule) => schedule switch
    {
        WeekDays.EveryDay => "Every day",
        WeekDays.Weekdays => "Weekdays",
        WeekDays.Weekends => "Weekends",
        _ => string.Join(", ", Days.Where(d => schedule.HasFlag(d.Day)).Select(d => d.Short)),
    };

    public static string Duration(int? minutes) => minutes switch
    {
        null or 0 => "No set time",
        < 60 => $"{minutes} min",
        60 => "1 hour",
        _ when minutes % 60 == 0 => $"{minutes / 60} hours",
        _ => $"{minutes / 60} h {minutes % 60} min",
    };

    public static string Goal(int? days) => days is null ? "Ongoing" : $"{days} days";

    /// <summary>"30 min · Weekdays".</summary>
    public static string Summary(Habit habit) => habit.DurationMinutes is null
        ? Schedule(habit.Schedule)
        : $"{Duration(habit.DurationMinutes)} · {Schedule(habit.Schedule)}";

    public static string DayCount(int n) => n == 1 ? "1 day" : $"{n.ToString(CultureInfo.CurrentCulture)} days";
}
