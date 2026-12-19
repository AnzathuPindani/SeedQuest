namespace StreakUp.Core;

[Flags]
public enum WeekDays
{
    None = 0,
    Monday = 1,
    Tuesday = 2,
    Wednesday = 4,
    Thursday = 8,
    Friday = 16,
    Saturday = 32,
    Sunday = 64,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekends = Saturday | Sunday,
    EveryDay = Weekdays | Weekends,
}

public static class WeekDaysExtensions
{
    public static bool Includes(this WeekDays days, DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => days.HasFlag(WeekDays.Monday),
        DayOfWeek.Tuesday => days.HasFlag(WeekDays.Tuesday),
        DayOfWeek.Wednesday => days.HasFlag(WeekDays.Wednesday),
        DayOfWeek.Thursday => days.HasFlag(WeekDays.Thursday),
        DayOfWeek.Friday => days.HasFlag(WeekDays.Friday),
        DayOfWeek.Saturday => days.HasFlag(WeekDays.Saturday),
        _ => days.HasFlag(WeekDays.Sunday),
    };
}

/// <param name="DurationMinutes">How long each session takes; null when the habit has no set time.</param>
/// <param name="GoalDays">How many completed days the user is aiming for; null for an ongoing habit.</param>
/// <param name="ReminderTime">Local time for a daily reminder on scheduled days; null for no reminder.</param>
public sealed record Habit(
    Guid Id,
    string Name,
    WeekDays Schedule,
    DateOnly StartDate,
    int? DurationMinutes = null,
    int? GoalDays = null,
    TimeOnly? ReminderTime = null)
{
    public int Xp => XpRules.ForDuration(DurationMinutes);

    public bool IsScheduledOn(DateOnly date) => date >= StartDate && Schedule.Includes(date.DayOfWeek);
}

/// <summary>
/// Completion events are the source of truth. Streaks, XP and badges are always derived from them,
/// so un-ticking a habit or editing history can never leave counters out of sync.
/// </summary>
public sealed class CompletionLog
{
    private readonly HashSet<(Guid HabitId, DateOnly Date)> _entries = [];

    public int Count => _entries.Count;

    public bool IsDone(Guid habitId, DateOnly date) => _entries.Contains((habitId, date));

    public void Set(Guid habitId, DateOnly date, bool done)
    {
        if (done) _entries.Add((habitId, date));
        else _entries.Remove((habitId, date));
    }

    public int CountFor(Guid habitId) => _entries.Count(e => e.HabitId == habitId);

    public void RemoveHabit(Guid habitId) => _entries.RemoveWhere(e => e.HabitId == habitId);

    public IEnumerable<(Guid HabitId, DateOnly Date)> Entries => _entries;
}

public static class GameClock
{
    /// <summary>Check-ins before the rollover hour count towards the previous day.</summary>
    public const int DefaultRolloverHour = 4;

    public static DateOnly ToGameDay(DateTime localTime, int rolloverHour = DefaultRolloverHour) =>
        DateOnly.FromDateTime(localTime.AddHours(-rolloverHour));
}

/// <summary>Which days can still be ticked or unticked: today and a short catch-up window, never the future.</summary>
public static class CheckInRules
{
    public const int CatchUpDays = 2;

    public static bool CanEdit(DateOnly date, DateOnly today) => date <= today && date >= today.AddDays(-CatchUpDays);
}
