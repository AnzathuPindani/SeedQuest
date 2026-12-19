using System.Collections.ObjectModel;
using StreakUp.App.Controls;
using StreakUp.App.Services;
using StreakUp.Core;

namespace StreakUp.App.ViewModels;

public sealed record HabitRow(
    Habit Habit,
    string Name,
    string Duration,
    string Schedule,
    string StreakText,
    string BestText,
    CellState TodayState,
    string TodayDescription,
    string GoalText,
    double GoalPercent,
    bool HasGoal,
    string XpText);

public sealed class HabitsViewModel
{
    private readonly AppState _state = AppState.Current;

    public ObservableCollection<HabitRow> Rows { get; } = [];

    public bool IsEmpty => Rows.Count == 0;
    public bool HasRows => Rows.Count > 0;

    public HabitsViewModel() => Reload();

    public void Reload()
    {
        Rows.Clear();
        var today = _state.Today;
        foreach (var habit in _state.Habits)
        {
            var source = new HabitStreakSource(habit, _state.Log, _state.Freezes);
            var current = StreakCalculator.Current(source, today);
            var best = StreakCalculator.Longest(source, today);
            var doneDays = _state.Log.CountFor(habit.Id);
            var todayState = DashboardViewModel.Map(StreakCalculator.Status(source, today, today));

            string goalText;
            double goalPercent = 0;
            if (habit.GoalDays is { } goal)
            {
                goalPercent = Math.Min(1, (double)doneDays / goal) * 100;
                goalText = doneDays >= goal ? $"Goal reached · {goal} days" : $"{doneDays} of {goal} days";
            }
            else
            {
                goalText = $"Ongoing · {HabitText.DayCount(doneDays)} done";
            }

            Rows.Add(new HabitRow(
                habit,
                habit.Name,
                HabitText.Duration(habit.DurationMinutes),
                HabitText.Schedule(habit.Schedule) + (habit.ReminderTime is { } at
                    ? $" · reminder {at.ToString("t", System.Globalization.CultureInfo.CurrentCulture)}"
                    : ""),
                HabitText.DayCount(current),
                $"Best {best}",
                todayState,
                $"{habit.Name} today: " + todayState switch
                {
                    CellState.Done => "done",
                    CellState.Open => "not done yet",
                    _ => "not scheduled",
                },
                goalText,
                goalPercent,
                habit.GoalDays is not null,
                $"+{habit.Xp} XP"));
        }
    }
}
