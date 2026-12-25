using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using StreakUp.App.Controls;
using StreakUp.App.Services;
using StreakUp.App.Services.Accounts;
using StreakUp.App.Views;
using StreakUp.Core;
using Windows.Graphics;
using Windows.System;

namespace StreakUp.App;

public enum Section { Today, Habits, Badges, Settings, Welcome }

public sealed partial class MainWindow : Window
{
    private bool _syncingMenu;

    public static MainWindow? Instance { get; private set; }

    public MainWindow()
    {
        Instance = this;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.Title = "SeedQuest by Akholo Farm";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Brand", "AppIcon.ico"));
        SizeToScreen();

        Root.ActualThemeChanged += (_, _) => UpdateCaptionButtons();
        ApplyTheme(AppState.Current.Theme);
        UpdateCaptionButtons();

        AddShortcut(VirtualKey.Number1, () => NavigateTo(Section.Today));
        AddShortcut(VirtualKey.Number2, () => NavigateTo(Section.Habits));
        AddShortcut(VirtualKey.Number3, () => NavigateTo(Section.Badges));
        AddShortcut(VirtualKey.Number4, () => NavigateTo(Section.Settings));
        AddShortcut(VirtualKey.N, () => NavigateTo(Section.Habits, openNewHabit: true));

        AppState.Current.Changed += UpdateLevelCard;
        UpdateLevelCard();

        var account = AccountManager.Current;
        if (!DemoMode.IsOn)
        {
            AppState.Current.Changed += RescheduleReminders;
            RescheduleReminders();
            ReminderService.Activated += OnReminderActivated;
            Closed += (_, _) => ReminderService.Unregister();

            account.Initialize(WinRT.Interop.WindowNative.GetWindowHandle(this));
            account.Changed += () => DispatcherQueue.TryEnqueue(UpdateAccountCard);
            SyncService.Current.Initialize();
        }
        UpdateAccountCard();

        FocusService.Current.Changed += UpdateFocusBar;
        FocusService.Current.Completed += (_, _) => DispatcherQueue.TryEnqueue(() => NavigateTo(_current));

        NavigateTo(AppState.Current.Onboarded ? Section.Today : Section.Welcome);
        Root.Loaded += async (_, _) =>
        {
            // Start without a keyboard focus ring on the menu.
            TodayNav.Focus(FocusState.Pointer);
            if (DemoMode.IsOn) return;
            await account.RestoreAsync();
            await SyncAndResolveAsync();
        };
    }

    private Section _current = Section.Today;

    public void ShowAndFocus()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }
        Activate();
    }

    /// <summary>Syncs with the cloud copy and, if both copies changed, asks which one to keep.</summary>
    public async Task SyncAndResolveAsync()
    {
        var sync = SyncService.Current;
        var outcome = await sync.SyncAsync();
        if (outcome == SyncOutcome.Conflict && sync.PendingConflict is { } remote)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = Root.XamlRoot,
                RequestedTheme = Root.ActualTheme,
                Title = "Your habits changed in two places",
                Content = $"This PC and {remote.Device} (saved {remote.SavedAt.LocalDateTime:d MMM, HH:mm}) both have changes " +
                          "that aren't in the other. Which copy do you want to keep? The other is replaced.",
                PrimaryButtonText = $"Use {remote.Device}'s copy",
                SecondaryButtonText = "Keep this PC's copy",
                DefaultButton = ContentDialogButton.Secondary,
            };
            var choice = await dialog.ShowAsync();
            await sync.ResolveConflictAsync(keepRemote: choice == ContentDialogResult.Primary);
            outcome = choice == ContentDialogResult.Primary ? SyncOutcome.Downloaded : SyncOutcome.Uploaded;
        }

        if (outcome == SyncOutcome.Downloaded) NavigateTo(_current);
    }

    private void RescheduleReminders()
    {
        var state = AppState.Current;
        ReminderService.Reschedule(state.Habits, state.Log, state.RemindersEnabled);
    }

    private void OnReminderActivated(string action, Guid? habitId, DateOnly? date) => DispatcherQueue.TryEnqueue(() =>
    {
        if (action == "done" && habitId is { } id && date is { } day)
        {
            if (AppState.Current.Habits.Any(h => h.Id == id) && CheckInRules.CanEdit(day, AppState.Current.Today))
            {
                AppState.Current.SetDone(id, day, true);
            }
            NavigateTo(_current);
            return;
        }
        ShowAndFocus();
        NavigateTo(Section.Today);
    });

    private void UpdateAccountCard()
    {
        var active = AccountManager.Current.Active;
        AccountName.Text = active is null ? "Sign in" : active.DisplayName ?? "Signed in";
        AccountDetail.Text = active is null ? "Back up your streaks" : $"Syncing with {active.StorageName}";
        AccountPicture.DisplayName = active?.DisplayName ?? "";
        AccountPicture.ProfilePicture = null;
        if (active?.Photo is { } bytes)
        {
            AccountPicture.ProfilePicture = Controls.ProfilePhoto.Load(bytes);
        }
    }

    private void Account_Click(object sender, RoutedEventArgs e) => NavigateTo(Section.Settings);

    /// <summary>Called after the window is shown; opens minimised when Windows started us at sign-in.</summary>
    public void ApplyLaunchMode()
    {
        if (Program.StartedAtSignIn && AppState.Current.StartMinimised && AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.Minimize();
        }
    }

    private void UpdateFocusBar() => DispatcherQueue.TryEnqueue(() =>
    {
        var focus = FocusService.Current;
        FocusBar.Visibility = focus.IsActive ? Visibility.Visible : Visibility.Collapsed;
        if (!focus.IsActive) return;

        var left = focus.Remaining;
        FocusTitle.Text = focus.IsPaused ? $"PAUSED · {focus.Habit!.Name.ToUpperInvariant()}" : $"FOCUSING ON {focus.Habit!.Name.ToUpperInvariant()}";
        FocusTime.Text = left.TotalHours >= 1 ? left.ToString(@"h\:mm\:ss") : left.ToString(@"mm\:ss");
        FocusFill.Width = BindHelpers.Star(focus.Progress * 100);
        FocusRest.Width = BindHelpers.StarRemaining(focus.Progress * 100);
        FocusPauseIcon.Glyph = focus.IsPaused ? "\uE768" : "\uE769";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(FocusPauseButton, focus.IsPaused ? "Resume" : "Pause");
        // Announce once a minute rather than every second.
        if (left.Seconds == 0) Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(FocusBar, $"Focus timer, {left.Minutes} minutes left");
    });

    private void FocusPause_Click(object sender, RoutedEventArgs e)
    {
        if (FocusService.Current.IsPaused) FocusService.Current.Resume();
        else FocusService.Current.Pause();
    }

    private void FocusStop_Click(object sender, RoutedEventArgs e) => FocusService.Current.Stop();

    public void ApplyTheme(ElementTheme theme) => Root.RequestedTheme = theme;

    public void NavigateTo(Section section, bool openNewHabit = false)
    {
        if (section == Section.Habits && openNewHabit && ContentFrame.Content is HabitsPage habitsPage)
        {
            _ = habitsPage.OpenNewAsync();
            return;
        }

        _syncingMenu = true;
        if (section == Section.Welcome)
        {
            foreach (var item in new[] { TodayNav, HabitsNav, BadgesNav, SettingsNav }) item.IsChecked = false;
        }
        else
        {
            MenuItem(section).IsChecked = true;
        }
        _syncingMenu = false;
        _current = section;

        var pageType = section switch
        {
            Section.Welcome => typeof(WelcomePage),
            Section.Habits => typeof(HabitsPage),
            Section.Badges => typeof(BadgesPage),
            Section.Settings => typeof(SettingsPage),
            _ => typeof(DashboardPage),
        };
        ContentFrame.Navigate(pageType, openNewHabit, new EntranceNavigationTransitionInfo());
        ContentFrame.BackStack.Clear();
    }

    private RadioButton MenuItem(Section section) => section switch
    {
        Section.Habits => HabitsNav,
        Section.Badges => BadgesNav,
        Section.Settings => SettingsNav,
        _ => TodayNav,
    };

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingMenu) return;
        if (Enum.TryParse<Section>((string)((FrameworkElement)sender).Tag, out var section)) NavigateTo(section);
    }

    private void UpdateLevelCard()
    {
        var summary = AppState.Current.Summary();
        var culture = CultureInfo.CurrentCulture;
        var level = summary.Level;
        LevelLabel.Text = $"LEVEL {level.Rank.Level}";
        RankTitle.Text = level.Rank.Title;
        XpFill.Width = BindHelpers.Star(level.Progress * 100);
        XpRest.Width = BindHelpers.StarRemaining(level.Progress * 100);
        XpLabel.Text = level.NextLevelXp is { } next
            ? $"{summary.TotalXp.ToString("N0", culture)} / {next.ToString("N0", culture)} XP"
            : $"{summary.TotalXp.ToString("N0", culture)} XP · top rank";
        StreakLabel.Text = summary.CurrentStreak == 0 ? "No streak yet" : $"{summary.CurrentStreak}-day streak";
    }

    private void AddShortcut(VirtualKey key, Action action)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
        accelerator.Invoked += (_, args) =>
        {
            args.Handled = true;
            action();
        };
        Root.KeyboardAccelerators.Add(accelerator);
    }

    private void SizeToScreen()
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Resize(new SizeInt32(
            Math.Min((int)(1400 * scale), work.Width),
            Math.Min((int)(940 * scale), work.Height)));
        AppWindow.Move(new PointInt32(work.X + (work.Width - AppWindow.Size.Width) / 2, work.Y + (work.Height - AppWindow.Size.Height) / 2));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(500 * scale);
            presenter.PreferredMinimumHeight = (int)(560 * scale);
        }
    }

    private void UpdateCaptionButtons()
    {
        var titleBar = AppWindow.TitleBar;
        var dark = Root.ActualTheme == ElementTheme.Dark;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        titleBar.ButtonHoverBackgroundColor = dark ? ColorHelper.FromArgb(0x20, 0xFF, 0xFF, 0xFF) : ColorHelper.FromArgb(0x14, 0, 0, 0);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
