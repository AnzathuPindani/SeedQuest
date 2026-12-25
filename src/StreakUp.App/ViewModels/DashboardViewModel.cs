using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StreakUp.App.Controls;
using StreakUp.App.Services;
using StreakUp.Core;

namespace StreakUp.App.ViewModels;

public sealed record CalendarCellItem(string Text, CellState State, string Description);

public sealed record DayChoice(DateOnly Date, string Name, string Label, bool IsSelected, string Description);

public sealed record WeekCellItem(string Label, CellState State, bool IsToday, string Description)
{
    public double LabelOpacity => IsToday ? 1 : 0.7;
}

public sealed record BadgeItem(string Title, string Subtitle, string Number, bool Earned, string BrushKey)
{
    public double Opacity => Earned ? 1 : 0.55;
}

public sealed partial class MissionItem(Habit habit, bool isDone, bool isToday, Action<MissionItem> onToggled) : ObservableObject
{
    public Habit Habit { get; } = habit;
    public bool IsToday { get; } = isToday;
    public int FocusMinutes => Habit.DurationMinutes ?? Services.FocusService.DefaultMinutes;
    public string FocusTip => $"Focus on {Habit.Name} for {HabitText.Duration(FocusMinutes)}. It's ticked when the timer ends.";

    /// <summary>The focus timer is offered for today's unfinished missions only.</summary>
    public bool CanFocus => IsToday && !IsDone;
    public string Name => Habit.Name;
    public string Detail => HabitText.Summary(Habit);
    public string XpText => $"+{Habit.Xp}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameOpacity), nameof(NameDecorations), nameof(CanFocus))]
    public partial bool IsDone { get; set; } = isDone;

    public double NameOpacity => IsDone ? 0.55 : 1;
    public Windows.UI.Text.TextDecorations NameDecorations =>
        IsDone ? Windows.UI.Text.TextDecorations.Strikethrough : Windows.UI.Text.TextDecorations.None;

    partial void OnIsDoneChanged(bool value) => onToggled(this);
}

public sealed partial class DashboardViewModel : ObservableObject
{
    private static readonly CultureInfo Culture = CultureInfo.CurrentCulture;

    private readonly AppState _state = AppState.Current;
    private readonly DateOnly _today;
    private DateOnly _month;

    public ObservableCollection<MissionItem> Missions { get; } = [];
    public ObservableCollection<WeekCellItem> Week { get; } = [];
    public ObservableCollection<CalendarCellItem> CalendarCells { get; } = [];
    public ObservableCollection<BadgeItem> Badges { get; } = [];
    public IReadOnlyList<string> WeekdayHeaders { get; } = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];

    public bool HasHabits => _state.Habits.Count > 0;
    public bool HasNoHabits => !HasHabits;
    public bool IsRestDay => HasHabits && Missions.Count == 0;

    /// <summary>Today plus the catch-up days, so a forgotten tick can still be added.</summary>
    public ObservableCollection<DayChoice> DayChoices { get; } = [];

    [ObservableProperty] public partial DateOnly MissionDate { get; set; }

    [ObservableProperty] public partial string Greeting { get; set; } = "";
    [ObservableProperty] public partial string DateText { get; set; } = "";
    [ObservableProperty] public partial string HeroStreak { get; set; } = "";
    [ObservableProperty] public partial string HeroSubtitle { get; set; } = "";
    [ObservableProperty] public partial string LevelText { get; set; } = "";
    [ObservableProperty] public partial string XpText { get; set; } = "";
    [ObservableProperty] public partial double LevelPercent { get; set; }
    [ObservableProperty] public partial string NextBadgeText { get; set; } = "";
    [ObservableProperty] public partial string MissionsSummary { get; set; } = "";
    [ObservableProperty] public partial string MissionsXpText { get; set; } = "";
    [ObservableProperty] public partial string MonthTitle { get; set; } = "";
    [ObservableProperty] public partial string YearText { get; set; } = "";
    [ObservableProperty] public partial string CalendarFooter { get; set; } = "";
    [ObservableProperty] public partial double DoneShare { get; set; }
    [ObservableProperty] public partial double RestShare { get; set; }
    [ObservableProperty] public partial double MissedShare { get; set; }
    [ObservableProperty] public partial string BadgesSummary { get; set; } = "";
    [ObservableProperty] public partial string BannerTitle { get; set; } = "";
    [ObservableProperty] public partial string BannerSubtitle { get; set; } = "";
    [ObservableProperty] public partial string FreezesText { get; set; } = "";
    [ObservableProperty] public partial string FreezesTooltip { get; set; } = "";

    public DashboardViewModel()
    {
        _today = _state.Today;
        _month = new DateOnly(_today.Year, _today.Month, 1);

        MissionDate = _today;
        BuildMissions();
        Refresh();
    }

    public void SelectDay(DateOnly date)
    {
        if (!CheckInRules.CanEdit(date, _today) || date == MissionDate) return;
        MissionDate = date;
        BuildMissions();
        Refresh();
    }

    private void BuildMissions()
    {
        Missions.Clear();
        foreach (var habit in _state.Habits.Where(h => h.IsScheduledOn(MissionDate)))
        {
            Missions.Add(new MissionItem(habit, _state.Log.IsDone(habit.Id, MissionDate), MissionDate == _today, OnMissionToggled));
        }
        OnPropertyChanged(nameof(IsRestDay));
    }

    private void BuildDayChoices()
    {
        DayChoices.Clear();
        for (var i = 0; i <= CheckInRules.CatchUpDays; i++)
        {
            var day = _today.AddDays(-i);
            var open = _state.Habits.Count(h => h.IsScheduledOn(day) && !_state.Log.IsDone(h.Id, day));
            var name = i switch { 0 => "Today", 1 => "Yesterday", _ => day.ToString("dddd", Culture) };
            DayChoices.Add(new DayChoice(day, name, i > 0 && open > 0 ? $"{name} · {open} left" : name, day == MissionDate,
                $"{day.ToString("dddd d MMMM", Culture)}, {(open == 0 ? "all done" : $"{open} not done")}"));
        }
    }

    private OverallStreakSource Overall => new(_state.Habits, _state.Log, _state.Freezes);

    [RelayCommand]
    private void PreviousMonth()
    {
        _month = _month.AddMonths(-1);
        BuildCalendar(Overall);
    }

    [RelayCommand]
    private void NextMonth()
    {
        _month = _month.AddMonths(1);
        BuildCalendar(Overall);
    }

    private void OnMissionToggled(MissionItem item)
    {
        _state.SetDone(item.Habit.Id, MissionDate, item.IsDone);
        Refresh();
    }

    private void Refresh()
    {
        var overall = Overall;
        var summary = _state.Summary();
        var current = summary.CurrentStreak;
        var best = summary.BestStreak;
        var todayDone = StreakCalculator.Status(overall, _today, _today) == DayStatus.Done;

        var hour = DateTime.Now.Hour;
        var part = hour < 12 ? "morning" : hour < 18 ? "afternoon" : "evening";
        Greeting = $"GOOD {part.ToUpperInvariant()}, {FirstName().ToUpperInvariant()}";
        DateText = _today.ToString("dddd, d MMMM", Culture);

        HeroStreak = HabitText.DayCount(current);
        HeroSubtitle = !HasHabits
            ? "Add your first habit to start a streak"
            : current >= best ? "Current streak · your best yet" : $"Current streak · your best is {best}";

        var level = summary.Level;
        LevelText = $"Level {level.Rank.Level} · {level.Rank.Title}";
        XpText = level.NextLevelXp is { } next
            ? $"{summary.TotalXp.ToString("N0", Culture)} / {next.ToString("N0", Culture)} XP"
            : $"{summary.TotalXp.ToString("N0", Culture)} XP";
        LevelPercent = level.Progress * 100;

        var badges = Core.Badges.Evaluate(best, current);
        var nextBadge = badges.FirstOrDefault(b => !b.Earned);
        NextBadgeText = nextBadge is null
            ? "Every badge earned"
            : $"Next badge: {nextBadge.Badge.Title} · {BadgeText.Remaining(nextBadge)}";

        var doneCount = Missions.Count(m => m.IsDone);
        var dayName = MissionDate == _today ? "" : MissionDate == _today.AddDays(-1) ? "Yesterday · " : $"{MissionDate.ToString("dddd", Culture)} · ";
        MissionsSummary = Missions.Count == 0 ? $"{dayName}Nothing scheduled" : $"{dayName}{doneCount} of {Missions.Count} done";
        BuildDayChoices();
        var xpLeft = Missions.Where(m => !m.IsDone).Sum(m => m.Habit.Xp);
        MissionsXpText = Missions.Count == 0 ? "Rest day"
            : xpLeft == 0 ? $"+{XpRules.PerfectDayBonus} bonus earned"
            : $"+{xpLeft} XP left";

        BuildWeek(overall);
        BuildCalendar(overall);
        CalendarFooter = !HasHabits
            ? "Every day you finish shows a sprout here."
            : current >= best
                ? $"You're on a {current}-day streak. That's your best yet."
                : $"You're on a {current}-day streak. Your best is {best}.";

        var consistency = StreakCalculator.Consistency(overall, _today.AddDays(-29), _today);
        DoneShare = consistency.DoneShare;
        RestShare = consistency.RestShare;
        MissedShare = consistency.MissedShare;

        Badges.Clear();
        // The two most recent earned badges, then the next ones to aim for.
        var shown = badges.Where(b => b.Earned).TakeLast(2).Concat(badges.Where(b => !b.Earned)).Take(4);
        foreach (var b in shown) Badges.Add(BadgeText.ToItem(b));
        BadgesSummary = $"{badges.Count(b => b.Earned)} of {badges.Count} earned";

        BannerTitle = current == 0 ? "Start a streak today" : $"You're on a {current}-day streak";
        var savedYesterday = _state.Freezes.Contains(_today.AddDays(-1));
        BannerSubtitle = todayDone
            ? "Today's done. See you tomorrow."
            : Missions.Count == 0
                ? "Nothing scheduled today. Enjoy the rest."
                : savedYesterday
                    ? "A rain day covered yesterday. Keep it going today."
                    : $"Keep it going. {_today.ToString("dddd", Culture)}'s still open.";

        var freezes = summary.RainDaysAvailable;
        FreezesText = freezes == 1 ? "1 rain day" : $"{freezes} rain days";
        FreezesTooltip = $"Earn a rain day for every {StreakFreezes.DaysPerFreeze} days in a row (hold up to {StreakFreezes.MaxHeld}). " +
                         "If you miss a day, one is used automatically and your streak survives.";
    }

    private void BuildWeek(IStreakSource overall)
    {
        Week.Clear();
        var monday = _today.AddDays(-(((int)_today.DayOfWeek + 6) % 7));
        for (var i = 0; i < 7; i++)
        {
            var d = monday.AddDays(i);
            var state = Map(StreakCalculator.Status(overall, d, _today));
            Week.Add(new WeekCellItem(d.ToString("ddd", Culture), state, d == _today, Describe(d, state)));
        }
    }

    private void BuildCalendar(IStreakSource overall)
    {
        MonthTitle = _month.ToString("MMMM", Culture);
        YearText = _month.Year.ToString(Culture);

        CalendarCells.Clear();
        var first = _month.AddDays(-(((int)_month.DayOfWeek + 6) % 7));
        for (var i = 0; i < 42; i++)
        {
            var d = first.AddDays(i);
            var state = d.Month != _month.Month
                ? CellState.Outside
                : Map(StreakCalculator.Status(overall, d, _today));
            CalendarCells.Add(new CalendarCellItem(d.Day.ToString(Culture), state, Describe(d, state)));
        }
    }

    internal static string Describe(DateOnly date, CellState state) => $"{date.ToString("dddd d MMMM", Culture)}, " + state switch
    {
        CellState.Done => "done",
        CellState.Frozen => "rain day, streak kept",
        CellState.Missed => "missed",
        CellState.Open => "today, not finished yet",
        CellState.Rest => "rest day",
        CellState.Outside => "other month",
        _ => "upcoming",
    };

    internal static CellState Map(DayStatus status) => status switch
    {
        DayStatus.Done => CellState.Done,
        DayStatus.Frozen => CellState.Frozen,
        DayStatus.Missed => CellState.Missed,
        DayStatus.Open => CellState.Open,
        DayStatus.Future => CellState.Future,
        _ => CellState.Rest,
    };

    private static string FirstName()
    {
        if (DemoMode.IsOn) return "Chikondi";
        var name = Environment.UserName.Split('.', ' ', '_')[0];
        return name.Length == 0 ? "there" : char.ToUpper(name[0], Culture) + name[1..].ToLower(Culture);
    }
}
