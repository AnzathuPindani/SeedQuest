using Microsoft.UI.Xaml;

namespace StreakUp.App.Controls;

/// <summary>Small converters used from x:Bind function bindings.</summary>
public static class BindHelpers
{
    public static GridLength Star(double value) => new(Math.Max(value, 0.001), GridUnitType.Star);

    public static GridLength StarRemaining(double percent) => Star(100 - percent);

    public static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static string Label(string action, string name) => $"{action} {name}";
}
