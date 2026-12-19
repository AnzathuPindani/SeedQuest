using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using StreakUp.App.Controls;
using StreakUp.App.Services;
using StreakUp.Core;

namespace StreakUp.App.Views;

/// <summary>First run: what StreakUp is, then add a first habit.</summary>
public sealed partial class WelcomePage : Page
{
    private static readonly string[] Ideas = ["Read", "Exercise", "Drink water", "Pray", "Study", "Plan tomorrow"];
    private static readonly int?[] Lengths = [null, 10, 15, 20, 30, 45, 60];
    private static readonly WeekDays[] DayOptions = [WeekDays.EveryDay, WeekDays.Weekdays, WeekDays.Weekends];

    public WelcomePage()
    {
        InitializeComponent();

        foreach (var idea in Ideas)
        {
            var chip = new Button { Content = idea, Style = (Style)Application.Current.Resources["SuGhostButton"] };
            chip.Click += (_, _) => NameBox.Text = idea;
            Suggestions.Children.Add(chip);
        }

        foreach (var minutes in Lengths) LengthBox.Items.Add(HabitText.Duration(minutes));
        LengthBox.SelectedIndex = 3;

        ShowStep(1);
    }

    private void ShowStep(int step)
    {
        Step1.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        StepText.Text = $"STEP {step} OF 2";
        Dot1.Fill = ThemeTokens.Brush(this, "SuBrandBrush");
        Dot2.Fill = ThemeTokens.Brush(this, step == 2 ? "SuBrandBrush" : "SuTrackBrush");
        if (step == 2) NameBox.Focus(FocusState.Programmatic);
    }

    private void Start_Click(object sender, RoutedEventArgs e) => ShowStep(2);
    private void Back_Click(object sender, RoutedEventArgs e) => ShowStep(1);

    private void Name_Changed(object sender, TextChangedEventArgs e) =>
        AddButton.IsEnabled = !string.IsNullOrWhiteSpace(NameBox.Text);

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var state = AppState.Current;
        state.SaveHabit(new Habit(Guid.NewGuid(), NameBox.Text.Trim(), DayOptions[Math.Max(0, DaysChoice.SelectedIndex)], state.Today,
            Lengths[Math.Max(0, LengthBox.SelectedIndex)]));
        Finish();
    }

    private void Sample_Click(object sender, RoutedEventArgs e)
    {
        AppState.Current.ReplaceWithSampleHistory();
        Finish();
    }

    private void Skip_Click(object sender, RoutedEventArgs e) => Finish();

    private static void Finish()
    {
        AppState.Current.Onboarded = true;
        MainWindow.Instance?.NavigateTo(Section.Today);
    }
}
