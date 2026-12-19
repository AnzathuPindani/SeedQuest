using StreakUp.Core;

namespace StreakUp.Core.Tests;

public class StreakCalculatorTests
{
    // Monday 5 January 2026.
    private static readonly DateOnly Monday = new(2026, 1, 5);
    private static readonly HashSet<DateOnly> NoFreezes = [];

    private static Habit NewHabit(WeekDays schedule, DateOnly? start = null) =>
        new(Guid.NewGuid(), "Habit", schedule, start ?? Monday);

    private static CompletionLog Done(Habit habit, params DateOnly[] dates)
    {
        var log = new CompletionLog();
        foreach (var d in dates) log.Set(habit.Id, d, true);
        return log;
    }

    [Fact]
    public void Unscheduled_days_do_not_break_the_streak()
    {
        var gym = NewHabit(WeekDays.Monday | WeekDays.Wednesday | WeekDays.Friday);
        var log = Done(gym, Monday, Monday.AddDays(2), Monday.AddDays(4), Monday.AddDays(7));
        var source = new HabitStreakSource(gym, log, NoFreezes);

        Assert.Equal(4, StreakCalculator.Current(source, today: Monday.AddDays(8)));
    }

    [Fact]
    public void Unfinished_today_keeps_the_streak_alive()
    {
        var read = NewHabit(WeekDays.EveryDay);
        var log = Done(read, Monday, Monday.AddDays(1), Monday.AddDays(2));
        var source = new HabitStreakSource(read, log, NoFreezes);
        var today = Monday.AddDays(3);

        Assert.Equal(DayStatus.Open, StreakCalculator.Status(source, today, today));
        Assert.Equal(3, StreakCalculator.Current(source, today));
    }

    [Fact]
    public void A_missed_day_resets_current_but_not_longest()
    {
        var read = NewHabit(WeekDays.EveryDay);
        var log = Done(read, Monday, Monday.AddDays(1), Monday.AddDays(2), Monday.AddDays(4));
        var source = new HabitStreakSource(read, log, NoFreezes);
        var today = Monday.AddDays(4);

        Assert.Equal(1, StreakCalculator.Current(source, today));
        Assert.Equal(3, StreakCalculator.Longest(source, today));
    }

    [Fact]
    public void A_frozen_day_bridges_the_streak_without_adding_to_it()
    {
        var read = NewHabit(WeekDays.EveryDay);
        var log = Done(read, Monday, Monday.AddDays(2));
        var source = new HabitStreakSource(read, log, new HashSet<DateOnly> { Monday.AddDays(1) });
        var today = Monday.AddDays(2);

        Assert.Equal(DayStatus.Frozen, StreakCalculator.Status(source, Monday.AddDays(1), today));
        Assert.Equal(2, StreakCalculator.Current(source, today));
    }

    [Fact]
    public void Overall_day_counts_only_when_every_scheduled_habit_is_done()
    {
        var daily = NewHabit(WeekDays.EveryDay);
        var weekdays = NewHabit(WeekDays.Weekdays);
        var log = new CompletionLog();
        var saturday = Monday.AddDays(5);
        log.Set(daily.Id, Monday, true);
        log.Set(daily.Id, saturday, true);
        var source = new OverallStreakSource([daily, weekdays], log, NoFreezes);

        Assert.Equal(DayStatus.Missed, StreakCalculator.Status(source, Monday, saturday));
        Assert.Equal(DayStatus.Done, StreakCalculator.Status(source, saturday, saturday));
    }

    [Fact]
    public void Check_ins_before_rollover_count_for_the_previous_day()
    {
        Assert.Equal(new DateOnly(2026, 1, 5), GameClock.ToGameDay(new DateTime(2026, 1, 6, 1, 30, 0)));
        Assert.Equal(new DateOnly(2026, 1, 6), GameClock.ToGameDay(new DateTime(2026, 1, 6, 4, 0, 0)));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-2, true)]
    [InlineData(-3, false)]
    [InlineData(1, false)]
    public void Only_today_and_the_last_two_days_can_be_caught_up(int offset, bool editable) =>
        Assert.Equal(editable, CheckInRules.CanEdit(Monday.AddDays(offset), Monday));

    [Fact]
    public void Catching_up_yesterday_mends_a_broken_streak()
    {
        var read = NewHabit(WeekDays.EveryDay);
        var log = Done(read, Monday, Monday.AddDays(2));
        var source = new HabitStreakSource(read, log, NoFreezes);
        var today = Monday.AddDays(2);
        Assert.Equal(1, StreakCalculator.Current(source, today));

        log.Set(read.Id, Monday.AddDays(1), true);

        Assert.Equal(3, StreakCalculator.Current(source, today));
    }
}

public class ProgressionTests
{
    [Theory]
    [InlineData(0, 1, 1000)]
    [InlineData(2999, 2, 3000)]
    [InlineData(7000, 4, 15000)]
    [InlineData(50000, 6, null)]
    public void Levels_follow_xp_thresholds(int xp, int level, int? next)
    {
        var info = Levels.For(xp);
        Assert.Equal(level, info.Rank.Level);
        Assert.Equal(next, info.NextLevelXp);
    }

    [Fact]
    public void Breaking_a_streak_keeps_milestone_xp_and_badges()
    {
        var start = new DateOnly(2026, 1, 5);
        var habit = new Habit(Guid.NewGuid(), "Read", WeekDays.EveryDay, start);
        var log = new CompletionLog();
        for (var i = 0; i < 7; i++) log.Set(habit.Id, start.AddDays(i), true);
        var today = start.AddDays(8); // day 7 missed, day 8 open

        var xp = XpRules.Total([habit], log, new HashSet<DateOnly>(), today);

        // 7 completions, 7 perfect days, and the 3- and 7-day milestones.
        Assert.Equal(7 * 10 + 7 * XpRules.PerfectDayBonus + 25 + 75, xp);
        Assert.True(Badges.Evaluate(longestStreak: 7, currentStreak: 0).Single(b => b.Badge.Id == "taking-root").Earned);
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData(15, 10)]
    [InlineData(30, 15)]
    [InlineData(60, 20)]
    [InlineData(120, 30)]
    public void Longer_sessions_earn_more_xp(int? minutes, int xp) => Assert.Equal(xp, XpRules.ForDuration(minutes));
}

public class HabitStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"streakup-test-{Guid.NewGuid():N}.db");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Habits_completions_and_settings_survive_a_reload()
    {
        var store = new Storage.HabitStore(_path);
        var day = new DateOnly(2026, 1, 5);
        var habit = new Habit(Guid.NewGuid(), "Gym", WeekDays.Monday | WeekDays.Friday, day,
            DurationMinutes: 45, GoalDays: 30, ReminderTime: new TimeOnly(18, 30));
        store.SaveHabit(habit);
        store.SaveHabit(habit with { Name = "Gym session" });
        store.SetCompletion(habit.Id, day, true);
        store.SetSetting("theme", "Dark");

        var (habits, log) = new Storage.HabitStore(_path).Load();

        Assert.Equal(habit with { Name = "Gym session" }, Assert.Single(habits));
        Assert.True(log.IsDone(habit.Id, day));
        Assert.Equal("Dark", store.GetSetting("theme"));
    }

    [Fact]
    public void Deleting_a_habit_removes_its_history()
    {
        var store = new Storage.HabitStore(_path);
        var day = new DateOnly(2026, 1, 5);
        var habit = new Habit(Guid.NewGuid(), "Read", WeekDays.EveryDay, day);
        store.SaveHabit(habit);
        store.SetCompletion(habit.Id, day, true);

        store.DeleteHabit(habit.Id);

        var (habits, log) = store.Load();
        Assert.Empty(habits);
        Assert.Equal(0, log.Count);
    }

    [Fact]
    public void A_snapshot_restores_exactly_what_was_exported()
    {
        var source = new Storage.HabitStore(_path);
        var day = new DateOnly(2026, 1, 5);
        var habit = new Habit(Guid.NewGuid(), "Read", WeekDays.Weekdays, day, 30, 66, new TimeOnly(7, 0));
        source.SaveHabit(habit);
        source.SetCompletion(habit.Id, day, true);
        var json = source.Export("PC-1").ToJson();

        var otherPath = Path.Combine(Path.GetTempPath(), $"streakup-test-{Guid.NewGuid():N}.db");
        try
        {
            var target = new Storage.HabitStore(otherPath);
            target.SaveHabit(new Habit(Guid.NewGuid(), "Old habit", WeekDays.EveryDay, day));
            target.Import(Storage.Snapshot.FromJson(json));

            var (habits, log) = target.Load();
            Assert.Equal(habit, Assert.Single(habits));
            Assert.True(log.IsDone(habit.Id, day));
            Assert.True(target.Export("PC-2").SameContentAs(source.Export("PC-1")));
        }
        finally
        {
            File.Delete(otherPath);
        }
    }

    [Fact]
    public void Databases_from_earlier_versions_gain_the_reminder_column()
    {
        using (var old = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_path};Pooling=False"))
        {
            old.Open();
            using var cmd = old.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE habits (id TEXT PRIMARY KEY, name TEXT NOT NULL, schedule INTEGER NOT NULL, start_date TEXT NOT NULL,
                    duration_minutes INTEGER NULL, goal_days INTEGER NULL, sort_order INTEGER NOT NULL DEFAULT 0);
                INSERT INTO habits (id, name, schedule, start_date) VALUES ('6f1c5b8e-1a2b-4c3d-8e9f-0a1b2c3d4e5f', 'Read', 127, '2026-01-05');
                """;
            cmd.ExecuteNonQuery();
        }

        var store = new Storage.HabitStore(_path);
        var habit = Assert.Single(store.Load().Habits);
        store.SaveHabit(habit with { ReminderTime = new TimeOnly(21, 0) });

        Assert.Equal(new TimeOnly(21, 0), Assert.Single(store.Load().Habits).ReminderTime);
    }
}

public class StreakFreezeTests
{
    private static readonly DateOnly Start = new(2026, 1, 5);

    private static (Habit Habit, CompletionLog Log) DailyHabitDoneOn(params int[] days)
    {
        var habit = new Habit(Guid.NewGuid(), "Read", WeekDays.EveryDay, Start);
        var log = new CompletionLog();
        foreach (var d in days) log.Set(habit.Id, Start.AddDays(d), true);
        return (habit, log);
    }

    [Fact]
    public void Seven_days_in_a_row_earn_a_freeze()
    {
        var (habit, log) = DailyHabitDoneOn(0, 1, 2, 3, 4, 5, 6);

        var state = StreakFreezes.Compute([habit], log, Start.AddDays(7));

        Assert.Equal(1, state.Available);
        Assert.Empty(state.UsedOn);
    }

    [Fact]
    public void A_missed_day_spends_a_freeze_and_keeps_the_streak()
    {
        var (habit, log) = DailyHabitDoneOn(0, 1, 2, 3, 4, 5, 6, 8);
        var today = Start.AddDays(8);

        var state = StreakFreezes.Compute([habit], log, today);
        var source = new OverallStreakSource([habit], log, state.UsedOn);

        Assert.Equal([Start.AddDays(7)], state.UsedOn);
        Assert.Equal(0, state.Available);
        Assert.Equal(8, StreakCalculator.Current(source, today));
    }

    [Fact]
    public void Freezes_are_capped_and_run_out()
    {
        // 21 straight days would earn 3, but only 2 can be held. Then 3 missed days: 2 frozen, 1 breaks the streak.
        var (habit, log) = DailyHabitDoneOn([.. Enumerable.Range(0, 21), 24]);
        var today = Start.AddDays(24);

        var state = StreakFreezes.Compute([habit], log, today);
        var source = new OverallStreakSource([habit], log, state.UsedOn);

        Assert.Equal(2, state.Earned);
        Assert.Equal(2, state.UsedOn.Count);
        Assert.Equal(1, StreakCalculator.Current(source, today));
    }

    [Fact]
    public void Today_never_spends_a_freeze()
    {
        var (habit, log) = DailyHabitDoneOn(0, 1, 2, 3, 4, 5, 6);

        var state = StreakFreezes.Compute([habit], log, Start.AddDays(7));

        Assert.Empty(state.UsedOn);
        Assert.Equal(1, state.Available);
    }
}
