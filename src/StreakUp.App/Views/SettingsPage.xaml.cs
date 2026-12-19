using Microsoft.Identity.Client;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using StreakUp.App.Services;
using StreakUp.App.Services.Accounts;
using StreakUp.Core.Auth;

namespace StreakUp.App.Views;

public sealed partial class SettingsPage : Page
{
    private static readonly ElementTheme[] Themes = [ElementTheme.Default, ElementTheme.Light, ElementTheme.Dark];
    private readonly AccountManager _accounts = AccountManager.Current;
    private readonly SyncService _sync = SyncService.Current;
    private bool _loading = true;

    public SettingsPage()
    {
        InitializeComponent();
        ThemeChoice.SelectedIndex = Array.IndexOf(Themes, AppState.Current.Theme);
        RemindersSwitch.IsOn = AppState.Current.RemindersEnabled;
        StartupSwitch.IsOn = StartupService.IsEnabled;
        MinimisedCheck.IsChecked = AppState.Current.StartMinimised;
        MinimisedCheck.IsEnabled = StartupSwitch.IsOn;
        PathText.Text = $"Saved in {AppState.Current.DatabasePath}";
        _loading = false;

        UpdateAccount();
        _accounts.Changed += OnAccountChanged;
        _sync.StatusChanged += OnSyncStatusChanged;
        Unloaded += (_, _) =>
        {
            _accounts.Changed -= OnAccountChanged;
            _sync.StatusChanged -= OnSyncStatusChanged;
        };
    }

    private void OnAccountChanged() => DispatcherQueue.TryEnqueue(UpdateAccount);
    private void OnSyncStatusChanged() => DispatcherQueue.TryEnqueue(() => SyncStatusText.Text = _sync.Status);

    private void UpdateAccount()
    {
        var active = _accounts.Active;
        var storage = string.Join(" or ", new[] { (_accounts.Microsoft.IsConfigured, "OneDrive"), (_accounts.Google.IsConfigured, "Google Drive") }
            .Where(s => s.Item1).Select(s => s.Item2));
        SyncIntroText.Text = storage.Length == 0
            ? "Optional. Sign in to back up your habits and pick up where you left off on another PC or your phone."
            : $"Optional. Sign in to back up your habits to your own {storage} and pick up where you left off on another PC or your phone.";
        DataIntroText.Text = active is not null
            ? $"Everything is saved on this PC, with a copy in your own {active.StorageName}."
            : storage.Length == 0
                ? "Everything is saved on this PC."
                : $"Everything is saved on this PC. Signing in adds a copy in your own {storage}.";
        NotConfiguredPanel.Visibility = _accounts.AnyConfigured ? Visibility.Collapsed : Visibility.Visible;
        SignInButtons.Visibility = active is null && _accounts.AnyConfigured ? Visibility.Visible : Visibility.Collapsed;
        MicrosoftButton.Visibility = _accounts.Microsoft.IsConfigured ? Visibility.Visible : Visibility.Collapsed;
        GoogleButton.Visibility = _accounts.Google.IsConfigured ? Visibility.Visible : Visibility.Collapsed;
        SignedInPanel.Visibility = active is null ? Visibility.Collapsed : Visibility.Visible;

        SettingsName.Text = active?.DisplayName ?? "";
        SettingsEmail.Text = active is null ? "" : $"{active.Email} · {active.ProviderName} account";
        SettingsPicture.DisplayName = active?.DisplayName ?? "";
        SettingsPicture.ProfilePicture = null;
        if (active?.Photo is { } bytes)
        {
            SettingsPicture.ProfilePicture = Controls.ProfilePhoto.Load(bytes);
        }
        RestoreButton.Content = active is null ? "Restore from backup" : $"Restore from {active.StorageName}";
        SyncStatusText.Text = _sync.Status;
    }

    private async void SignInMicrosoft_Click(object sender, RoutedEventArgs e) => await SignInAsync(CloudProvider.Microsoft);

    private async void SignInGoogle_Click(object sender, RoutedEventArgs e) => await SignInAsync(CloudProvider.Google);

    private async Task SignInAsync(CloudProvider provider)
    {
        MicrosoftButton.IsEnabled = GoogleButton.IsEnabled = false;
        if (provider == CloudProvider.Google) SyncStatusText.Text = "Finish signing in in your browser…";
        try
        {
            await RunAccountActionAsync(async () =>
            {
                await _accounts.SignInAsync(provider);
                if (MainWindow.Instance is { } window)
                {
                    window.ShowAndFocus();
                    await window.SyncAndResolveAsync();
                }
            });
        }
        finally
        {
            MicrosoftButton.IsEnabled = GoogleButton.IsEnabled = true;
        }
    }

    private async void SignOut_Click(object sender, RoutedEventArgs e) =>
        await RunAccountActionAsync(_accounts.SignOutAsync);

    private async void BackUp_Click(object sender, RoutedEventArgs e) =>
        await RunAccountActionAsync(async () => await _sync.UploadAsync());

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        var storage = _accounts.Active?.StorageName ?? "your backup";
        if (await ConfirmAsync($"Restore from {storage}?", $"Your habits on this PC are replaced with the copy in your {storage}.", "Restore"))
        {
            await RunAccountActionAsync(async () => await _sync.RestoreAsync());
        }
    }

    private async Task RunAccountActionAsync(Func<Task> action)
    {
        AccountError.Visibility = Visibility.Collapsed;
        try
        {
            await action();
        }
        catch (MsalClientException ex) when (ex.ErrorCode == MsalError.AuthenticationCanceledError)
        {
            // The user closed the sign-in window; nothing to report.
        }
        catch (AuthorizationException ex) when (ex.Cancelled)
        {
            // Cancelled in the browser or timed out.
        }
        catch (Exception ex) when (ex is MsalException or AuthorizationException or HttpRequestException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            AccountError.Text = $"Something went wrong: {ex.Message}";
            AccountError.Visibility = Visibility.Visible;
        }
        UpdateAccount();
    }
    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeChoice.SelectedIndex < 0) return;
        var theme = Themes[ThemeChoice.SelectedIndex];
        AppState.Current.Theme = theme;
        MainWindow.Instance?.ApplyTheme(theme);
    }

    private void Reminders_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var state = AppState.Current;
        state.RemindersEnabled = RemindersSwitch.IsOn;
        ReminderService.Reschedule(state.Habits, state.Log, state.RemindersEnabled);
    }

    private void TestReminder_Click(object sender, RoutedEventArgs e) => ReminderService.ShowTest();

    private void Startup_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        StartupService.SetEnabled(StartupSwitch.IsOn);
        MinimisedCheck.IsEnabled = StartupSwitch.IsOn;
    }

    private void Minimised_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        AppState.Current.StartMinimised = MinimisedCheck.IsChecked == true;
    }

    private async void Sample_Click(object sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Load sample history?", "This replaces your habits and history with 45 days of example data.", "Replace"))
        {
            AppState.Current.ReplaceWithSampleHistory();
            StatusText.Text = "Sample history loaded.";
        }
    }

    private async void Erase_Click(object sender, RoutedEventArgs e)
    {
        var message = _accounts.Active is not null
            ? "All habits, check-ins and streaks are deleted from this PC, and your cloud backup is updated to match. This can't be undone."
            : "All habits, check-ins and streaks are deleted. This can't be undone.";
        if (await ConfirmAsync("Erase everything?", message, "Erase"))
        {
            AppState.Current.EraseEverything();
            StatusText.Text = "All habits and history erased.";
        }
    }

    private async Task<bool> ConfirmAsync(string title, string message, string action)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = title,
            Content = message,
            PrimaryButtonText = action,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
