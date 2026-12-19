namespace StreakUp.App.Services;

/// <summary>Writes unhandled errors to %LOCALAPPDATA%\StreakUp\crash.log so problems can be reported.</summary>
public static class CrashLog
{
    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreakUp", "crash.log");


    public static void Write(string where, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.AppendAllText(FilePath, $"[{DateTimeOffset.Now:O}] {where}: {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Never let logging itself crash the app.
        }
    }
}
