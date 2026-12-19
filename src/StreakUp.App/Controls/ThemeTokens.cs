using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace StreakUp.App.Controls;

internal static class ThemeTokens
{
    private static readonly Windows.UI.ViewManagement.AccessibilitySettings Accessibility = new();

    /// <summary>Resolves a design-token brush for the element's current (possibly overridden) theme.</summary>
    public static Brush Brush(FrameworkElement element, string key)
    {
        var theme = Accessibility.HighContrast ? "HighContrast" : element.ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        foreach (var dictionary in Application.Current.Resources.MergedDictionaries)
        {
            if (dictionary.ThemeDictionaries.TryGetValue(theme, out var themed)
                && ((ResourceDictionary)themed).TryGetValue(key, out var value))
            {
                return (Brush)value;
            }
        }
        return (Brush)Application.Current.Resources[key];
    }

    /// <summary>A bundled Poppins weight, e.g. "SuFontSemiBold".</summary>
    public static FontFamily Font(string key) => (FontFamily)Application.Current.Resources[key];

    public static Geometry Geometry(string pathData) =>
        (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), pathData);

    public const string Sprout =
        "M11.2,21 L12.8,21 L12.8,11.5 L11.2,11.5 Z M12,13.5 Q5,14 3.5,7 Q10.5,6.5 12,13.5 Z M12,11.5 Q12.5,4 20.5,2.5 Q20.5,10.5 12,11.5 Z";
    public const string SproutSeed = "M11,21.5 A1,1 0 1 1 13,21.5 Z";
    public const string RainCloud =
        "M7,14 A3.6,3.6 0 0 1 7.6,6.9 A5,5 0 0 1 16.8,7.6 A3.3,3.3 0 0 1 17,14 Z M8.5,17 L7.5,20 M12.5,17 L11.5,20 M16.5,17 L15.5,20";
    public const string Shield =
        "M12,1 L22,5 L22,13 C22,19.5 17.7,24.8 12,27 C6.3,24.8 2,19.5 2,13 L2,5 Z";
}
