namespace StreakUp.Core;

public enum DayStatus
{
    /// <summary>Before the habit existed.</summary>
    NotStarted,
    /// <summary>Nothing scheduled; does not break or extend a streak.</summary>
    Rest,
    Done,
    /// <summary>A streak freeze protected the day.</summary>
    Frozen,
    Missed,
    /// <summary>Today, scheduled and not finished yet. Does not break the streak.</summary>
    Open,
    Future,
}

public interface IStreakSource
{
    DateOnly Start { get; }
    bool IsScheduled(DateOnly date);
    bool IsDone(DateOnly date);
    bool IsFrozen(DateOnly date);
}

/// <summary>One habit, following its own schedule.</summary>
public sealed class HabitStreakSource(Habit habit, CompletionLog log, IReadOnlySet<DateOnly> freezes) : IStreakSource
{
    public DateOnly Start => habit.StartDate;
    public bool IsScheduled(DateOnly date) => habit.IsScheduledOn(date);
    public bool IsDone(DateOnly date) => log.IsDone(habit.Id, date);
    public bool IsFrozen(DateOnly date) => freezes.Contains(date);
}

/// <summary>
/// The headline streak: a day counts when every habit scheduled that day is done.
/// Days with nothing scheduled are rest days.
/// </summary>
public sealed class OverallStreakSource(IReadOnlyList<Habit> habits, CompletionLog log, IReadOnlySet<DateOnly> freezes) : IStreakSource
{
    public DateOnly Start => habits.Count == 0 ? DateOnly.MaxValue : habits.Min(h => h.StartDate);
    public bool IsScheduled(DateOnly date) => habits.Any(h => h.IsScheduledOn(date));
    public bool IsDone(DateOnly date) =>
        habits.Where(h => h.IsScheduledOn(date)).All(h => log.IsDone(h.Id, date)) && IsScheduled(date);
    public bool IsFrozen(DateOnly date) => freezes.Contains(date);
}

public static class StreakCalculator
{
    public static DayStatus Status(IStreakSource source, DateOnly date, DateOnly today)
    {
        if (date > today) return DayStatus.Future;
        if (date < source.Start) return DayStatus.NotStarted;
        if (!source.IsScheduled(date)) return DayStatus.Rest;
        if (source.IsDone(date)) return DayStatus.Done;
        if (date == today) return DayStatus.Open;
        return source.IsFrozen(date) ? DayStatus.Frozen : DayStatus.Missed;
    }

    public static int Current(IStreakSource source, DateOnly today)
    {
        var count = 0;
        for (var d = today; d >= source.Start; d = d.AddDays(-1))
        {
            switch (Status(source, d, today))
            {
                case DayStatus.Done: count++; break;
                case DayStatus.Missed: return count;
            }
        }
        return count;
    }

    public static int Longest(IStreakSource source, DateOnly today)
    {
        int best = 0, run = 0;
        for (var d = source.Start; d <= today; d = d.AddDays(1))
        {
            switch (Status(source, d, today))
            {
                case DayStatus.Done: best = Math.Max(best, ++run); break;
                case DayStatus.Missed: run = 0; break;
            }
        }
        return best;
    }

    public static Consistency Consistency(IStreakSource source, DateOnly from, DateOnly today)
    {
        int done = 0, rest = 0, missed = 0;
        for (var d = from; d <= today; d = d.AddDays(1))
        {
            switch (Status(source, d, today))
            {
                case DayStatus.Done: done++; break;
                case DayStatus.Rest or DayStatus.Frozen: rest++; break;
                case DayStatus.Missed: missed++; break;
            }
        }
        return new Consistency(done, rest, missed);
    }
}

public readonly record struct Consistency(int Done, int Rest, int Missed)
{
    public int Total => Done + Rest + Missed;
    public double DoneShare => Total == 0 ? 0 : (double)Done / Total;
    public double RestShare => Total == 0 ? 0 : (double)Rest / Total;
    public double MissedShare => Total == 0 ? 0 : (double)Missed / Total;
}
