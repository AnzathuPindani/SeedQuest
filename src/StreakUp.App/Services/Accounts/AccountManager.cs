namespace StreakUp.App.Services.Accounts;

/// <summary>Holds the Microsoft and Google providers and remembers which one (if any) the user signed in with.</summary>
public sealed class AccountManager
{
    private const string ProviderKey = "account_provider";

    public static AccountManager Current { get; } = new();

    private AccountManager()
    {
        Microsoft = new MicrosoftAccount();
        Google = new GoogleAccount();
    }

    public event Action? Changed;

    public MicrosoftAccount Microsoft { get; }
    public GoogleAccount Google { get; }

    /// <summary>The signed-in account, or null when using StreakUp signed out.</summary>
    public ICloudAccount? Active { get; private set; }

    public bool AnyConfigured => Microsoft.IsConfigured || Google.IsConfigured;

    public void Initialize(nint windowHandle) => Microsoft.Initialize(windowHandle);

    /// <summary>Quietly resumes the account used last time.</summary>
    public async Task RestoreAsync()
    {
        var saved = Enum.TryParse<CloudProvider>(AppState.Current.Store.GetSetting(ProviderKey), out var p) ? p : CloudProvider.None;
        var account = For(saved);
        if (account is not null && await account.RestoreAsync())
        {
            Active = account;
            Changed?.Invoke();
        }
    }

    public async Task SignInAsync(CloudProvider provider)
    {
        var account = For(provider) ?? throw new ArgumentOutOfRangeException(nameof(provider));
        if (Active is not null && Active != account) await SignOutAsync();

        await account.SignInAsync();
        Active = account;
        AppState.Current.Store.SetSetting(ProviderKey, provider.ToString());
        Changed?.Invoke();
    }

    public async Task SignOutAsync()
    {
        if (Active is { } account) await account.SignOutAsync();
        Active = null;
        AppState.Current.Store.SetSetting(ProviderKey, CloudProvider.None.ToString());
        Changed?.Invoke();
    }

    private ICloudAccount? For(CloudProvider provider) => provider switch
    {
        CloudProvider.Microsoft => Microsoft,
        CloudProvider.Google => Google,
        _ => null,
    };
}
