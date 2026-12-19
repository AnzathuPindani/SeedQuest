namespace StreakUp.Core;

public sealed record FreezeState(IReadOnlySet<DateOnly> UsedOn, int Available, int Earned, int CurrentRun = 0)
{
    public static readonly FreezeState None = new(new HashSet<DateOnly>(), 0, 0);

    /// <summary>Full days still needed to earn the next freeze; 0 when already holding the maximum.</summary>
    public int DaysToNext => Available >= StreakFreezes.MaxHeld ? 0 : StreakFreezes.DaysPerFreeze - CurrentRun % StreakFreezes.DaysPerFreeze;
}

/// <summary>
/// Streak freezes, derived from history like everything else:
/// every <see cref="DaysPerFreeze"/> completed days in a row earns one (up to <see cref="MaxHeld"/>),
/// and a missed scheduled day automatically spends one so the streak survives.
/// </summary>
public static class StreakFreezes
{
    public const int DaysPerFreeze = 7;
    public const int MaxHeld = 2;

    public static FreezeState Compute(IReadOnlyList<Habit> habits, CompletionLog log, DateOnly today)
    {
        var used = new HashSet<DateOnly>();
        var source = new OverallStreakSource(habits, log, used);
        int run = 0, held = 0, earned = 0;

        void Earn()
        {
            run++;
            if (run % DaysPerFreeze == 0 && held < MaxHeld)
            {
                held++;
                earned++;
            }
        }

        // Today is still open, so it can earn a freeze but never spends one.
        for (var d = source.Start; d <= today; d = d.AddDays(1))
        {
            if (!source.IsScheduled(d)) continue;
            if (source.IsDone(d))
            {
                Earn();
            }
            else if (d < today)
            {
                if (held > 0)
                {
                    held--;
                    used.Add(d);
                }
                else
                {
                    run = 0;
                }
            }
        }

        return new FreezeState(used, held, earned, run);
    }
}
