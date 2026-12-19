using System.Globalization;
using StreakUp.App.ViewModels;
using StreakUp.Core;

namespace StreakUp.App.Services;

/// <summary>How streak badges read on screen.</summary>
public static class BadgeText
{
    public static BadgeItem ToItem(BadgeProgress b) => new(
        b.Badge.Title,
        b.Earned ? b.Badge.Description : Remaining(b),
        b.Badge.StreakDays.ToString(CultureInfo.CurrentCulture),
        b.Earned,
        b.Badge.StreakDays == 1 ? "SuSuccessBrush" : "SuAccentBrush");

    public static string Remaining(BadgeProgress b) => $"{HabitText.DayCount(b.DaysToGo)} to go";
}
