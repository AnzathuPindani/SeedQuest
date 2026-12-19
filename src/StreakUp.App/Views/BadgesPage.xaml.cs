using Microsoft.UI.Xaml.Controls;
using StreakUp.App.ViewModels;

namespace StreakUp.App.Views;

public sealed partial class BadgesPage : Page
{
    public BadgesViewModel ViewModel { get; } = new();

    public BadgesPage()
    {
        InitializeComponent();
    }
}
