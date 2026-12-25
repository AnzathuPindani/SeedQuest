namespace StreakUp.App.Services;

/// <summary>
/// Demo mode for screenshots and demos: set SEEDQUEST_DEMO_DIR to a folder and SeedQuest keeps its data there,
/// runs alongside the normal copy, and never touches Windows reminders, sign-in or cloud backups.
/// </summary>
public static class DemoMode
{
    public static string? Folder { get; } = Environment.GetEnvironmentVariable("SEEDQUEST_DEMO_DIR") is { Length: > 0 } dir ? dir : null;

    public static bool IsOn => Folder is not null;
}
