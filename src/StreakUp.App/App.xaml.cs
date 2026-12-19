using Microsoft.UI.Xaml;
using StreakUp.App.Services;

namespace StreakUp.App;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => CrashLog.Write("ui", e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
            _window.ApplyLaunchMode();
        }
        catch (Exception ex)
        {
            CrashLog.Write("launch", ex);
            throw;
        }
    }

    /// <summary>Called when someone launches StreakUp again while it's already running.</summary>
    public static void BringToFront() =>
        MainWindow.Instance?.DispatcherQueue.TryEnqueue(() => MainWindow.Instance.ShowAndFocus());
}
