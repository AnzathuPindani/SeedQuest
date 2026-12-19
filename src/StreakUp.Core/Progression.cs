namespace StreakUp.Core;

public sealed record Rank(int Level, string Title, int MinXp);

public sealed record LevelInfo(Rank Rank, int TotalXp, int? NextLevelXp)
{
    public double Progress => NextLevelXp is { } next
        ? (double)(TotalXp - Rank.MinXp) / (next - Rank.MinXp)
        : 1.0;
}

public static class Levels
{
    // Tuned for roughly 80–100 XP on a good day: Apprentice in ~2 weeks, Focused in ~3 months, Legend in ~1 year.
    public static readonly IReadOnlyList<Rank> Ranks =
    [
        new(1, "Seedling", 0),
        new(2, "Grower", 1000),
        new(3, "Farmhand", 3000),
        new(4, "Farmer", 7000),
        new(5, "Master Farmer", 15000),
        new(6, "Akholo Legend", 30000),
    ];

    public static LevelInfo For(int totalXp)
    {
        var index = Ranks.Count - 1;
        while (index > 0 && totalXp < Ranks[index].MinXp) index--;
        int? next = index + 1 < Ranks.Count ? Ranks[index + 1].MinXp : null;
        return new LevelInfo(Ranks[index], totalXp, next);
    }
}

public static class XpRules
{
    public const int PerfectDayBonus = 30;

    /// <summary>
    /// XP per check-in comes from the session length, not from user input,
    /// so longer habits are worth more without letting anyone set their own reward.
    /// </summary>
    public static int ForDuration(int? minutes) => minutes switch
    {
        null or <= 15 => 10,
        <= 30 => 15,
        <= 60 => 20,
        _ => 30,
    };

    /// <summary>One-off bonuses, granted the first time the overall streak reaches each length.</summary>
    public static readonly IReadOnlyList<(int Days, int Bonus)> StreakMilestones =
    [
        (3, 25), (7, 75), (14, 120), (30, 250), (100, 1000),
    ];

    /// <summary>
    /// XP is recomputed from history. Milestones use the longest streak ever reached,
    /// so breaking a streak never takes earned XP away.
    /// </summary>
    public static int Total(IReadOnlyList<Habit> habits, CompletionLog log, IReadOnlySet<DateOnly> freezes, DateOnly today)
    {
        var byId = habits.ToDictionary(h => h.Id);
        var xp = log.Entries.Where(e => byId.ContainsKey(e.HabitId) && e.Date <= today).Sum(e => byId[e.HabitId].Xp);

        var overall = new OverallStreakSource(habits, log, freezes);
        for (var d = overall.Start; d <= today; d = d.AddDays(1))
        {
            if (overall.IsScheduled(d) && overall.IsDone(d)) xp += PerfectDayBonus;
        }

        var longest = StreakCalculator.Longest(overall, today);
        xp += StreakMilestones.Where(m => longest >= m.Days).Sum(m => m.Bonus);
        return xp;
    }
}

public sealed record Badge(string Id, string Title, string Description, int StreakDays);

public sealed record BadgeProgress(Badge Badge, bool Earned, int DaysToGo);

public static class Badges
{
    public static readonly IReadOnlyList<Badge> All =
    [
        new("first-sprout", "First Sprout", "Finish a full day", 1),
        new("taking-root", "Taking Root", "7-day streak", 7),
        new("green-thumb", "Green Thumb", "14-day streak", 14),
        new("deep-roots", "Deep Roots", "30-day streak", 30),
        new("evergreen", "Evergreen", "60-day streak", 60),
        new("baobab", "Baobab", "100-day streak", 100),
    ];

    /// <summary>Badges are earned from the best streak ever, so they are never taken away.</summary>
    public static IReadOnlyList<BadgeProgress> Evaluate(int longestStreak, int currentStreak) =>
        All.Select(b => new BadgeProgress(b, longestStreak >= b.StreakDays, Math.Max(0, b.StreakDays - currentStreak))).ToList();
}