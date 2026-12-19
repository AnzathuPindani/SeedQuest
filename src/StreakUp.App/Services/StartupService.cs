using Microsoft.Win32;

namespace StreakUp.App.Services;

/// <summary>
/// Optional "start with Windows". Uses the per-user Run key, so no admin rights are needed and the user can
/// also turn it off in Settings › Apps › Startup. (The MSIX/Store build will switch to a StartupTask.)
/// </summary>
public static class StartupService
{
    public const string MinimisedSwitch = "--minimized";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SeedQuest";
    private const string OldValueName = "StreakUp";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string command
                && command.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.DeleteValue(OldValueName, throwOnMissingValue: false);
        if (enabled) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" {MinimisedSwitch}");
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
