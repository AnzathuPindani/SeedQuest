using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using StreakUp.Core;
using StreakUp.Core.Storage;
using Windows.UI.Notifications;

namespace StreakUp.App.Services;

/// <summary>
/// Windows reminders for habits, using the Windows App SDK notification APIs. The next week's reminders
/// are scheduled with Windows itself, so they appear even when StreakUp is closed. Ticking a habit
/// (in the app or with the reminder's "Done" button) removes that day's reminder.
/// </summary>
public static class ReminderService
{
    /// <summary>Fixed app identity so scheduled reminders and click handling belong to the same app.</summary>
    public const string AppUserModelId = "AkholoFarms.StreakUp";

    private const int DaysAhead = 7;
    private const string ActionKey = "action";
    private const string HabitKey = "habit";
    private const string DateKey = "date";
    private static bool _registered;

    /// <summary>Raised on a background thread when the user clicks a reminder while the app is running.</summary>
    public static event Action<string, Guid?, DateOnly?>? Activated;

    /// <summary>Command-line switch for the one-time registration helper (see <see cref="EnsureRegisteredOnce"/>).</summary>
    public const string RegisterSwitch = "--register-notifications";

    /// <summary>
    /// Windows App SDK ends an unpackaged process shortly after its very first notification registration.
    /// To keep the user's first launch alive, that one-time registration runs in a short-lived helper copy of the app.
    /// It's redone if the registration points at a different .exe (renamed, moved or reinstalled), so a
    /// reminder's "Done" button always launches the app that's actually installed.
    /// </summary>
    public static void EnsureRegisteredOnce()
    {
        var aumidPath = $@"Software\Classes\AppUserModelId\{AppUserModelId}";
        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(aumidPath))
        {
            if (key?.GetValue("CustomActivator") is string clsid)
            {
                using var server = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Software\Classes\CLSID\{clsid}\LocalServer32");
                if (server?.GetValue(null) is string command && command.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                // Stale: forget the old registration so a fresh one is made for this .exe.
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\CLSID\{clsid}", throwOnMissingSubKey: false);
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(aumidPath, throwOnMissingSubKey: false);
            }
        }

        try
        {
            using var helper = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, RegisterSwitch)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            helper?.WaitForExit(15_000);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Notification registration helper failed: {ex.Message}");
        }
    }

    /// <summary>Must run at the very start of Main, before the activation arguments are read.</summary>
    public static void Register()
    {
        try
        {
            SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
            AppNotificationManager.Default.NotificationInvoked += (_, e) =>
            {
                var (action, habit, date) = Parse(e.Arguments);
                Activated?.Invoke(action, habit, date);
            };
            AppNotificationManager.Default.Register("SeedQuest", LogoUri());
            _registered = true;
        }
        catch (COMException ex)
        {
            // Notifications can be blocked by policy; the app still works without them.
            System.Diagnostics.Debug.WriteLine($"Notifications unavailable: {ex.Message}");
        }
    }

    public static void Unregister()
    {
        if (_registered) AppNotificationManager.Default.Unregister();
    }

    /// <summary>
    /// When a reminder's "Done" button launched StreakUp (it wasn't running), record the check-in
    /// and reschedule without opening a window. Returns false when the app should open normally.
    /// </summary>
    public static bool TryHandleLaunch(AppNotificationActivatedEventArgs args)
    {
        var (action, habitId, date) = Parse(args.Arguments);
        if (action != "done") return false;

        if (habitId is { } id && date is { } day)
        {
            var store = new HabitStore(AppState.DefaultDatabasePath());
            var (habits, _) = store.Load();
            if (habits.Any(h => h.Id == id) && CheckInRules.CanEdit(day, GameClock.ToGameDay(DateTime.Now)))
            {
                store.SetCompletion(id, day, true);
                store.SetSetting("last_change", DateTimeOffset.Now.ToString("O"));
            }
            var (updated, log) = store.Load();
            Reschedule(updated, log, store.GetSetting("reminders") != "off");
        }
        return true;
    }

    public static void Reschedule(IReadOnlyList<Habit> habits, CompletionLog log, bool enabled)
    {
        if (!_registered) return;
        try
        {
            var notifier = ToastNotificationManager.CreateToastNotifier(AppUserModelId);
            foreach (var scheduled in notifier.GetScheduledToastNotifications()) notifier.RemoveFromSchedule(scheduled);
            if (!enabled) return;

            var now = DateTime.Now;
            var today = GameClock.ToGameDay(now);
            var freezes = StreakFreezes.Compute(habits, log, today);
            var streak = StreakCalculator.Current(new OverallStreakSource(habits, log, freezes.UsedOn), today);

            for (var i = 0; i < DaysAhead; i++)
            {
                var day = today.AddDays(i);
                foreach (var habit in habits.Where(h => h.ReminderTime is not null && h.IsScheduledOn(day) && !log.IsDone(h.Id, day)))
                {
                    var at = FireTime(day, habit.ReminderTime!.Value);
                    if (at <= now.AddSeconds(5)) continue;

                    var xml = new Windows.Data.Xml.Dom.XmlDocument();
                    xml.LoadXml(Build(habit, day, streak).BuildNotification().Payload);
                    notifier.AddToSchedule(new ScheduledToastNotification(xml, at)
                    {
                        Tag = habit.Id.ToString("N")[..16],
                        Group = day.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                    });
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or ArgumentException)
        {
            System.Diagnostics.Debug.WriteLine($"Couldn't schedule reminders: {ex.Message}");
        }
    }

    public static void ShowTest()
    {
        if (!_registered) return;
        var notification = new AppNotificationBuilder()
            .AddArgument(ActionKey, "open")
            .SetAppLogoOverride(LogoUri())
            .AddText("Reminders are on")
            .AddText("This is how SeedQuest will nudge you when a habit is due.")
            .BuildNotification();
        AppNotificationManager.Default.Show(notification);
    }

    public static void ShowFocusDone(Habit habit, bool ticked)
    {
        if (!_registered) return;
        var notification = new AppNotificationBuilder()
            .AddArgument(ActionKey, "open")
            .SetAppLogoOverride(LogoUri())
            .AddText($"{habit.Name}: focus session done")
            .AddText(ticked ? $"Ticked for today. +{habit.Xp} XP." : "Nice work. It was already ticked for today.")
            .BuildNotification();
        AppNotificationManager.Default.Show(notification);
    }

    /// <summary>Reminder times before the day rollover (4 am) belong to the night after that game day.</summary>
    internal static DateTime FireTime(DateOnly gameDay, TimeOnly time)
    {
        var at = gameDay.ToDateTime(time);
        return time.Hour < GameClock.DefaultRolloverHour ? at.AddDays(1) : at;
    }

    private static AppNotificationBuilder Build(Habit habit, DateOnly day, int streak)
    {
        var detail = habit.DurationMinutes is null ? "" : $"{HabitText.Duration(habit.DurationMinutes)}. ";
        var nudge = streak > 0 ? $"Keep your {streak}-day streak going." : "Today's still open.";
        var date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new AppNotificationBuilder()
            .AddArgument(ActionKey, "open")
            .AddArgument(HabitKey, habit.Id.ToString())
            .AddArgument(DateKey, date)
            .SetAppLogoOverride(LogoUri())
            .AddText($"Time for {habit.Name}")
            .AddText($"{detail}{nudge}")
            .AddButton(new AppNotificationButton("Done")
                .AddArgument(ActionKey, "done").AddArgument(HabitKey, habit.Id.ToString()).AddArgument(DateKey, date))
            .AddButton(new AppNotificationButton("Open SeedQuest").AddArgument(ActionKey, "open"));
    }

    private static (string Action, Guid? Habit, DateOnly? Date) Parse(IDictionary<string, string> args) => (
        args.TryGetValue(ActionKey, out var action) ? action : "open",
        args.TryGetValue(HabitKey, out var habit) && Guid.TryParse(habit, out var id) ? id : null,
        args.TryGetValue(DateKey, out var date)
            && DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null);

    private static Uri LogoUri() => new(Path.Combine(AppContext.BaseDirectory, "Assets", "Brand", "AppTile.png"));

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SetCurrentProcessExplicitAppUserModelID(string appId);
}
