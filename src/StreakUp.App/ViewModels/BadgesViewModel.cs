using System.Globalization;
using StreakUp.App.Services;
using StreakUp.Core;

namespace StreakUp.App.ViewModels;

public sealed record RankRow(string Level, string Title, string Range, bool IsCurrent, bool IsReached)
{
    public double Opacity => IsReached ? 1 : 0.5;
}

public sealed class BadgesViewModel
{
    public BadgesViewModel()
    {
        var state = AppState.Current;
        var summary = state.Summary();
        var culture = CultureInfo.CurrentCulture;

        Badges = Core.Badges.Evaluate(summary.BestStreak, summary.CurrentStreak).Select(BadgeText.ToItem).ToList();

        var ranks = Levels.Ranks;
        Ranks = ranks.Select((r, i) => new RankRow(
                $"LV {r.Level:00}",
                r.Title,
                i + 1 < ranks.Count
                    ? $"{r.MinXp.ToString("N0", culture)}–{(ranks[i + 1].MinXp - 1).ToString("N0", culture)} XP"
                    : $"{r.MinXp.ToString("N0", culture)}+ XP",
                r.Level == summary.Level.Rank.Level,
                summary.TotalXp >= r.MinXp))
            .ToList();

        Summary = $"{Badges.Count(b => b.Earned)} of {Badges.Count} badges · {summary.TotalXp.ToString("N0", culture)} XP · best streak {HabitText.DayCount(summary.BestStreak)}";

        var freezes = state.FreezeState;
        FreezesTitle = freezes.Available == 1 ? "You have 1 rain day" : $"You have {freezes.Available} rain days";
        FreezesProgress = freezes.DaysToNext == 0
            ? $"You're holding the most you can ({StreakFreezes.MaxHeld})."
            : $"{HabitText.DayCount(freezes.DaysToNext)} in a row until your next one.";
        FreezesUsed = freezes.UsedOn.Count == 0
            ? "None used yet."
            : $"Used {freezes.UsedOn.Count} so far, most recently on {freezes.UsedOn.Max().ToString("d MMMM", culture)}.";
    }

    public string FreezesTitle { get; }
    public string FreezesProgress { get; }
    public string FreezesUsed { get; }

    public IReadOnlyList<BadgeItem> Badges { get; }
    public IReadOnlyList<RankRow> Ranks { get; }
    public string Summary { get; }
}
