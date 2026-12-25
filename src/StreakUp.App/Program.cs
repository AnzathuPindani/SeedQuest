using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
using StreakUp.App.Services;

namespace StreakUp.App;

public static class Program
{
    private const string InstanceKey = "StreakUp.Main";

    /// <summary>True when Windows launched StreakUp at sign-in (see StartupService).</summary>
    public static bool StartedAtSignIn { get; private set; }

    // Held for the app's lifetime: if the GC collects it, Windows App SDK ends the process.
    private static AppInstance? _mainInstance;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            CrashLog.Write("startup", ex);
            throw;
        }
    }

    private static int Run(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        if (args.Contains(ReminderService.RegisterSwitch))
        {
            // One-time helper: register for notifications, then exit (see ReminderService.EnsureRegisteredOnce).
            ReminderService.Register();
            return 0;
        }

        StartedAtSignIn = args.Contains(StartupService.MinimisedSwitch);

        if (DemoMode.IsOn)
        {
            Directory.CreateDirectory(DemoMode.Folder!);
            _mainInstance = AppInstance.FindOrRegisterForKey(InstanceKey + ".Demo");
            XamlCheckProcessRequirements();
            Application.Start(p =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                _ = new App();
            });
            return 0;
        }

        // Notifications must be registered before the activation arguments are read.
        ReminderService.EnsureRegisteredOnce();
        ReminderService.Register();
        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();

        // A reminder's "Done" button can launch us just to record a check-in; do that without any UI.
        if (activation.Kind == ExtendedActivationKind.AppNotification
            && activation.Data is AppNotificationActivatedEventArgs notification
            && ReminderService.TryHandleLaunch(notification))
        {
            return 0;
        }

        var mainInstance = _mainInstance = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (!mainInstance.IsCurrent)
        {
            RedirectTo(mainInstance, activation);
            return 0;
        }

        mainInstance.Activated += (_, _) => App.BringToFront();

        XamlCheckProcessRequirements();
        Application.Start(p =>
        {
            try
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App();
            }
            catch (Exception ex)
            {
                CrashLog.Write("app start", ex);
                throw;
            }
        });
        return 0;
    }

    /// <summary>Hands this launch to the running StreakUp and brings its window to the front.</summary>
    private static void RedirectTo(AppInstance mainInstance, AppActivationArguments activation)
    {
        // RedirectActivationToAsync must not block the STA thread, so wait on a worker.
        using var done = new ManualResetEventSlim();
        Task.Run(async () =>
        {
            await mainInstance.RedirectActivationToAsync(activation);
            done.Set();
        });
        done.Wait(TimeSpan.FromSeconds(10));

        // This process was just launched by the user, so it may hand foreground rights to the running one.
        try
        {
            var hwnd = Process.GetProcessById((int)mainInstance.ProcessId).MainWindowHandle;
            if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
        }
        catch (ArgumentException)
        {
            // The other instance exited in the meantime.
        }
    }

    [DllImport("Microsoft.ui.xaml.dll")]
    private static extern void XamlCheckProcessRequirements();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
