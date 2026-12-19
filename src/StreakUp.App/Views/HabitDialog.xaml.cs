using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using StreakUp.App.Services;
using StreakUp.Core;

namespace StreakUp.App.Views;

/// <summary>Create or edit a habit: what, how long each time, which days, and for how long overall.</summary>
public sealed partial class HabitDialog : ContentDialog
{
    private static readonly int?[] PresetDurations = [null, 5, 10, 15, 20, 30, 45, 60, 90, 120, 180];
    private const int DefaultDuration = 30;
    private const int MaxDuration = 12 * 60;
    private static readonly int?[] Goals = [null, 7, 14, 21, 30, 66, 100];
    private static readonly (WeekDays Day, string Label, string Name)[] Days =
    [
        (WeekDays.Monday, "M", "Monday"), (WeekDays.Tuesday, "T", "Tuesday"), (WeekDays.Wednesday, "W", "Wednesday"),
        (WeekDays.Thursday, "T", "Thursday"), (WeekDays.Friday, "F", "Friday"), (WeekDays.Saturday, "S", "Saturday"),
        (WeekDays.Sunday, "S", "Sunday"),
    ];

    private readonly Habit? _existing;
    private readonly List<ToggleButton> _dayButtons = [];
    private readonly List<int?> _durations = [.. PresetDurations];

    /// <summary>The created or edited habit, set when the user saves.</summary>
    public Habit? Result { get; private set; }

    public HabitDialog(Habit? existing)
    {
        _existing = existing;
        InitializeComponent();

        Title = existing is null ? "New habit" : "Edit habit";
        PrimaryButtonText = existing is null ? "Add habit" : "Save";

        foreach (var days in Goals) GoalBox.Items.Add(days is null ? "Ongoing (no end date)" : $"{days} days");

        foreach (var (day, label, name) in Days)
        {
            var button = new ToggleButton
            {
                Content = label,
                Width = 40,
                Height = 40,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(20),
                Tag = day,
            };
            AutomationProperties.SetName(button, name);
            ToolTipService.SetToolTip(button, name);
            button.Checked += OnInputChanged;
            button.Unchecked += OnInputChanged;
            _dayButtons.Add(button);
            DayToggles.Children.Add(button);
        }

        NameBox.Text = existing?.Name ?? "";
        RebuildDurationItems();
        SelectDuration(existing is null ? DefaultDuration : existing.DurationMinutes);
        GoalBox.SelectedIndex = Math.Max(0, Array.IndexOf(Goals, existing?.GoalDays));
        SetDays(existing?.Schedule ?? WeekDays.EveryDay);
        ReminderSwitch.IsOn = existing?.ReminderTime is not null;
        ReminderPicker.Time = (existing?.ReminderTime ?? new TimeOnly(19, 0)).ToTimeSpan();

        Opened += (_, _) => NameBox.Focus(FocusState.Programmatic);
        UpdateState();
    }

    private void RebuildDurationItems()
    {
        DurationBox.Items.Clear();
        foreach (var minutes in _durations) DurationBox.Items.Add(HabitText.Duration(minutes));
    }

    /// <summary>Selects a session length, adding it to the list first if it isn't a preset.</summary>
    private void SelectDuration(int? minutes)
    {
        if (!_durations.Contains(minutes))
        {
            _durations.Add(minutes);
            _durations.Sort((a, b) => (a ?? 0).CompareTo(b ?? 0));
            RebuildDurationItems();
        }
        DurationBox.SelectedIndex = _durations.IndexOf(minutes);
    }

    /// <summary>Accepts typed lengths such as "25", "25 min", "1.5 h" or "2 hours".</summary>
    internal static int? ParseMinutes(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            text.Trim().ToLowerInvariant(), @"^(\d+(?:[.,]\d+)?)\s*(h|hr|hrs|hour|hours|m|min|mins|minute|minutes)?$");
        if (!match.Success) return null;
        var value = double.Parse(match.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
        var minutes = (int)Math.Round(match.Groups[2].Value.StartsWith('h') ? value * 60 : value);
        return minutes is > 0 and <= MaxDuration ? minutes : null;
    }

    private void Duration_TextSubmitted(ComboBox sender, ComboBoxTextSubmittedEventArgs args)
    {
        args.Handled = true;
        var known = _durations.FindIndex(d => HabitText.Duration(d).Equals(args.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        if (known >= 0)
        {
            DurationBox.SelectedIndex = known;
        }
        else if (ParseMinutes(args.Text) is { } minutes)
        {
            SelectDuration(minutes);
        }
        else
        {
            PreviewText.Text = "Type a length like 25, 40 min or 1.5 h (up to 12 hours).";
            return;
        }
        UpdateState();
    }

    private WeekDays SelectedDays => _dayButtons
        .Where(b => b.IsChecked == true)
        .Aggregate(WeekDays.None, (all, b) => all | (WeekDays)b.Tag);

    private int? SelectedDuration => DurationBox.SelectedIndex >= 0 ? _durations[DurationBox.SelectedIndex] : null;
    private int? SelectedGoal => GoalBox.SelectedIndex >= 0 ? Goals[GoalBox.SelectedIndex] : null;

    private TimeOnly? SelectedReminder => ReminderSwitch.IsOn ? TimeOnly.FromTimeSpan(ReminderPicker.Time) : null;

    private void SetDays(WeekDays days)
    {
        foreach (var b in _dayButtons) b.IsChecked = days.HasFlag((WeekDays)b.Tag);
    }

    private void EveryDay_Click(object sender, RoutedEventArgs e) => SetDays(WeekDays.EveryDay);
    private void Weekdays_Click(object sender, RoutedEventArgs e) => SetDays(WeekDays.Weekdays);
    private void Weekends_Click(object sender, RoutedEventArgs e) => SetDays(WeekDays.Weekends);

    private void OnInputChanged(object sender, object e) => UpdateState();

    private void UpdateState()
    {
        if (PreviewText is null) return;

        var name = NameBox.Text.Trim();
        var days = SelectedDays;
        IsPrimaryButtonEnabled = name.Length > 0 && days != WeekDays.None;

        if (days == WeekDays.None)
        {
            PreviewText.Text = "Pick at least one day.";
            return;
        }

        var xp = XpRules.ForDuration(SelectedDuration);
        var when = HabitText.Schedule(days).ToLowerInvariant();
        var length = SelectedDuration is null ? "" : $"{HabitText.Duration(SelectedDuration)}, ";
        var reminder = SelectedReminder is { } r ? $" Reminder at {r.ToString("t", System.Globalization.CultureInfo.CurrentCulture)}." : "";
        ReminderPicker.IsEnabled = ReminderSwitch.IsOn;
        var goal = SelectedGoal is { } g ? $" Goal: {g} days." : "";
        PreviewText.Text = $"{(name.Length > 0 ? name : "This habit")}: {length}{when}. Worth +{xp} XP each time.{goal}{reminder}";
    }

    private void OnPrimaryClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0 || SelectedDays == WeekDays.None)
        {
            args.Cancel = true;
            return;
        }

        Result = _existing is null
            ? new Habit(Guid.NewGuid(), name, SelectedDays, AppState.Current.Today, SelectedDuration, SelectedGoal, SelectedReminder)
            : _existing with
            {
                Name = name,
                Schedule = SelectedDays,
                DurationMinutes = SelectedDuration,
                GoalDays = SelectedGoal,
                ReminderTime = SelectedReminder,
            };
    }
}
