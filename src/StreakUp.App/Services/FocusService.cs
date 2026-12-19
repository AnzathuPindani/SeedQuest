using Microsoft.UI.Dispatching;
using StreakUp.Core;

namespace StreakUp.App.Services;

/// <summary>
/// One focus session at a time on a habit. It counts down to an end time (not tick by tick), so it stays
/// right if the PC sleeps. When it finishes, the habit is ticked for the day the session started.
/// </summary>
public sealed class FocusService
{
    public const int DefaultMinutes = 25;

    public static FocusService Current { get; } = new();

    private DispatcherQueueTimer? _timer;
    private DateTime _endsAt;
    private TimeSpan _remainingWhenPaused;

    /// <summary>Raised every second while running, and on start, pause, resume and stop.</summary>
    public event Action? Changed;

    /// <summary>Raised when a session runs to the end. The bool says whether the habit was ticked by it.</summary>
    public event Action<Habit, bool>? Completed;

    public Habit? Habit { get; private set; }
    public DateOnly Day { get; private set; }
    public TimeSpan Length { get; private set; }
    public bool IsActive => Habit is not null;
    public bool IsPaused { get; private set; }

    public TimeSpan Remaining
    {
        get
        {
            if (!IsActive) return TimeSpan.Zero;
            var left = IsPaused ? _remainingWhenPaused : _endsAt - DateTime.Now;
            return left < TimeSpan.Zero ? TimeSpan.Zero : left;
        }
    }

    public double Progress => Length.TotalSeconds <= 0 ? 0 : 1 - Remaining.TotalSeconds / Length.TotalSeconds;

    public void Start(Habit habit)
    {
        Habit = habit;
        Day = AppState.Current.Today;
        Length = TimeSpan.FromMinutes(habit.DurationMinutes ?? DefaultMinutes);
        _endsAt = DateTime.Now + Length;
        IsPaused = false;

        _timer ??= CreateTimer();
        _timer.Start();
        Changed?.Invoke();
    }

    public void Pause()
    {
        if (!IsActive || IsPaused) return;
        _remainingWhenPaused = Remaining;
        IsPaused = true;
        _timer?.Stop();
        Changed?.Invoke();
    }

    public void Resume()
    {
        if (!IsActive || !IsPaused) return;
        _endsAt = DateTime.Now + _remainingWhenPaused;
        IsPaused = false;
        _timer?.Start();
        Changed?.Invoke();
    }

    public void Stop()
    {
        _timer?.Stop();
        Habit = null;
        IsPaused = false;
        Changed?.Invoke();
    }

    private DispatcherQueueTimer CreateTimer()
    {
        var timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += (_, _) =>
        {
            if (Remaining <= TimeSpan.Zero) Finish();
            else Changed?.Invoke();
        };
        return timer;
    }

    private void Finish()
    {
        var habit = Habit!;
        var day = Day;
        Stop();

        var state = AppState.Current;
        var ticked = false;
        if (state.Habits.Any(h => h.Id == habit.Id) && CheckInRules.CanEdit(day, state.Today) && !state.Log.IsDone(habit.Id, day))
        {
            state.SetDone(habit.Id, day, true);
            ticked = true;
        }

        ReminderService.ShowFocusDone(habit, ticked);
        Completed?.Invoke(habit, ticked);
    }
}
