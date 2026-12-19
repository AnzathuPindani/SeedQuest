using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using StreakUp.App.ViewModels;

namespace StreakUp.App.Views;

public sealed partial class DashboardPage : Page
{
    public DashboardViewModel ViewModel { get; } = new();

    public DashboardPage()
    {
        InitializeComponent();
    }

    private void NewHabit_Click(object sender, RoutedEventArgs e) => MainWindow.Instance?.NavigateTo(Section.Habits, openNewHabit: true);

    private void Day_Checked(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is DateOnly day) ViewModel.SelectDay(day);
    }

    private void Focus_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is Core.Habit habit) Services.FocusService.Current.Start(habit);
    }
}
