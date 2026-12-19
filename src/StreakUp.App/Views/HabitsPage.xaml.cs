using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using StreakUp.App.Services;
using StreakUp.App.ViewModels;
using StreakUp.Core;

namespace StreakUp.App.Views;

public sealed partial class HabitsPage : Page
{
    public HabitsViewModel ViewModel { get; } = new();

    public HabitsPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is true)
        {
            Loaded += OpenNewOnce;
        }
    }

    private async void OpenNewOnce(object sender, RoutedEventArgs e)
    {
        Loaded -= OpenNewOnce;
        await OpenEditorAsync(null);
    }

    public Task OpenNewAsync() => OpenEditorAsync(null);

    private async void New_Click(object sender, RoutedEventArgs e) => await OpenEditorAsync(null);

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is Habit habit) await OpenEditorAsync(habit);
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not Habit habit) return;

        var confirm = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = $"Delete “{habit.Name}”?",
            Content = "Its check-in history goes too. Badges and XP you've already earned from other habits stay.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Keep it",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
        {
            AppState.Current.DeleteHabit(habit.Id);
            Refresh();
        }
    }

    private async Task OpenEditorAsync(Habit? habit)
    {
        var dialog = new HabitDialog(habit) { XamlRoot = XamlRoot, RequestedTheme = ActualTheme };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && dialog.Result is { } result)
        {
            AppState.Current.SaveHabit(result);
            Refresh();
        }
    }

    private void Refresh()
    {
        ViewModel.Reload();
        Bindings.Update();
    }
}
