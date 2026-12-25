using Microsoft.UI.Xaml;
using StreakUp.App.ViewModels;
using StreakUp.Core;
using StreakUp.Core.Storage;

namespace StreakUp.App.Services;

public sealed record ProgressSummary(int CurrentStreak, int BestStreak, int TotalXp, LevelInfo Level, int RainDaysAvailable);

/// <summary>
/// Single source of truth for the running app. Every change is written straight to SQLite,
/// then <see cref="Changed"/> fires so the menu, reminders and sync can react.
/// </summary>
public sealed class AppState
{
    private const string ThemeKey = "theme";
    private const string RemindersKey = "reminders";
    private const string LastChangeKey = "last_change";
    private const string OnboardedKey = "onboarded";
    private const string StartupKey = "start_minimised";

    public static AppState Current { get; } = Create();

    private static AppState Create()
    {
        try { return new(new HabitStore(DefaultDatabasePath())); }
        catch (Exception ex) { CrashLog.Write("state", ex); throw; }
    }

    private readonly HabitStore _store;
    private List<Habit> _habits = [];
    private FreezeState _freezes = FreezeState.None;

    private AppState(HabitStore store)
    {
        _store = store;
        Reload();
        // A fresh demo starts with the sample history so it is ready to show.
        if (DemoMode.IsOn && _habits.Count == 0 && !Onboarded)
        {
            ReplaceWithSampleHistory();
            Onboarded = true;
        }
    }

    /// <summary>Raised after any change to habits or check-ins (not for settings).</summary>
    public event Action? Changed;

    public HabitStore Store => _store;
    public IReadOnlyList<Habit> Habits => _habits;
    public CompletionLog Log { get; private set; } = new();

    /// <summary>Days protected by an automatically spent rain day (streak freeze).</summary>
    public IReadOnlySet<DateOnly> Freezes => _freezes.UsedOn;
    public FreezeState FreezeState => _freezes;
    public DateOnly Today => GameClock.ToGameDay(DateTime.Now);
    public string DatabasePath => _store.DatabasePath;

    public ElementTheme Theme
    {
        get => Enum.TryParse<ElementTheme>(_store.GetSetting(ThemeKey), out var t) ? t : ElementTheme.Default;
        set => _store.SetSetting(ThemeKey, value.ToString());
    }

    public bool RemindersEnabled
    {
        get => _store.GetSetting(RemindersKey) != "off";
        set => _store.SetSetting(RemindersKey, value ? "on" : "off");
    }

    /// <summary>True once the user has finished or skipped the welcome.</summary>
    public bool Onboarded
    {
        get => _store.GetSetting(OnboardedKey) == "1" || _habits.Count > 0;
        set => _store.SetSetting(OnboardedKey, value ? "1" : "0");
    }

    /// <summary>When launched at sign-in, open minimised instead of in front.</summary>
    public bool StartMinimised
    {
        get => _store.GetSetting(StartupKey) != "0";
        set => _store.SetSetting(StartupKey, value ? "1" : "0");
    }

    /// <summary>When habits or check-ins last changed on this PC; used to decide sync direction.</summary>

    public DateTimeOffset? LastChange =>
        DateTimeOffset.TryParse(_store.GetSetting(LastChangeKey), out var t) ? t : null;

    public ProgressSummary Summary()
    {
        var overall = new OverallStreakSource(_habits, Log, Freezes);
        var xp = XpRules.Total(_habits, Log, Freezes, Today);
        return new ProgressSummary(
            StreakCalculator.Current(overall, Today),
            StreakCalculator.Longest(overall, Today),
            xp,
            Levels.For(xp),
            _freezes.Available);
    }

    public void SaveHabit(Habit habit)
    {
        _store.SaveHabit(habit);
        var index = _habits.FindIndex(h => h.Id == habit.Id);
        if (index >= 0) _habits[index] = habit;
        else _habits.Add(habit);
        OnChanged();
    }

    public void DeleteHabit(Guid id)
    {
        _store.DeleteHabit(id);
        _habits.RemoveAll(h => h.Id == id);
        Log.RemoveHabit(id);
        OnChanged();
    }

    public void SetDone(Guid habitId, DateOnly date, bool done)
    {
        if (!CheckInRules.CanEdit(date, Today))
        {
            throw new InvalidOperationException($"Days older than {CheckInRules.CatchUpDays} days can't be changed.");
        }
        _store.SetCompletion(habitId, date, done);
        Log.Set(habitId, date, done);
        OnChanged();
    }

    public void ReplaceWithSampleHistory()
    {
        var (habits, log) = SampleData.Create(Today, farmTeam: DemoMode.IsOn);
        _store.EraseHistory();
        foreach (var habit in habits) _store.SaveHabit(habit);
        foreach (var (habitId, date) in log.Entries) _store.SetCompletion(habitId, date, true);
        Reload();
        OnChanged();
    }

    public void EraseEverything()
    {
        _store.EraseHistory();
        Reload();
        OnChanged();
    }

    /// <summary>Replaces local data with a snapshot from OneDrive, without marking it as a local change.</summary>
    public void ApplySnapshot(Snapshot snapshot)
    {
        _store.Import(snapshot);
        _store.SetSetting(LastChangeKey, snapshot.SavedAt.ToString("O"));
        Reload();
        Changed?.Invoke();
    }

    /// <summary>Re-reads the database, e.g. after a reminder's "Done" button updated it from another process.</summary>
    public void Refresh()
    {
        Reload();
        Changed?.Invoke();
    }

    private void OnChanged()
    {
        _store.SetSetting(LastChangeKey, DateTimeOffset.Now.ToString("O"));
        _freezes = StreakFreezes.Compute(_habits, Log, Today);
        Changed?.Invoke();
    }

    private void Reload()
    {
        (_habits, Log) = _store.Load();
        _freezes = StreakFreezes.Compute(_habits, Log, Today);
    }

    public static string DefaultDatabasePath() => DemoMode.Folder is { } demo
        ? Path.Combine(demo, "streakup.db")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreakUp", "streakup.db");
}
