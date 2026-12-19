using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Broker;

namespace StreakUp.App.Services.Accounts;

/// <summary>
/// Microsoft account sign-in through the Windows account broker (WAM): accounts already on the PC are
/// offered first, so it's usually one click. Backups go to the user's OneDrive app folder (Apps/StreakUp).
/// </summary>
public sealed class MicrosoftAccount : ICloudAccount
{
    private const string BackupPath = "me/drive/special/approot:/streakup-backup.json:/content";
    private static readonly HttpClient Graph = new() { BaseAddress = new Uri("https://graph.microsoft.com/v1.0/") };

    private IPublicClientApplication? _client;
    private IAccount? _account;

    public CloudProvider Provider => CloudProvider.Microsoft;
    public string ProviderName => "Microsoft";
    public string StorageName => "OneDrive";
    public bool IsConfigured => AuthConfig.MicrosoftConfigured;
    public bool IsSignedIn => _account is not null;
    public string? DisplayName { get; private set; }
    public string? Email { get; private set; }
    public byte[]? Photo { get; private set; }

    /// <summary>Must be called once with the main window handle so sign-in prompts appear over it.</summary>
    public void Initialize(nint windowHandle)
    {
        if (!IsConfigured || _client is not null) return;

        _client = PublicClientApplicationBuilder.Create(AuthConfig.MicrosoftClientId)
            .WithAuthority(AuthConfig.MicrosoftAuthority)
            .WithDefaultRedirectUri()
            .WithParentActivityOrWindow(() => windowHandle)
            .WithBroker(new BrokerOptions(BrokerOptions.OperatingSystems.Windows) { Title = "SeedQuest" })
            .Build();
    }

    public async Task<bool> RestoreAsync()
    {
        if (_client is null) return false;
        try
        {
            var account = (await _client.GetAccountsAsync()).FirstOrDefault();
            if (account is null) return false;
            await OnSignedInAsync(await _client.AcquireTokenSilent(AuthConfig.MicrosoftScopes, account).ExecuteAsync());
            return true;
        }
        catch (MsalException)
        {
            // Needs the user again (password changed, consent revoked...).
            return false;
        }
    }

    public async Task SignInAsync()
    {
        if (_client is null) throw new InvalidOperationException("Microsoft sign-in isn't set up in this build.");
        var result = await _client.AcquireTokenInteractive(AuthConfig.MicrosoftScopes)
            .WithPrompt(Prompt.SelectAccount)
            .ExecuteAsync();
        await OnSignedInAsync(result);
    }

    public async Task SignOutAsync()
    {
        if (_client is not null && _account is not null) await _client.RemoveAsync(_account);
        _account = null;
        DisplayName = Email = null;
        Photo = null;
    }

    public async Task<string?> DownloadBackupAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, BackupPath);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    public async Task UploadBackupAsync(string json)
    {
        using var response = await SendAsync(HttpMethod.Put, BackupPath, new StringContent(json, Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetTokenAsync());
        return await Graph.SendAsync(request);
    }

    private async Task<string> GetTokenAsync()
    {
        if (_client is null || _account is null) throw new InvalidOperationException("Not signed in.");
        try
        {
            return (await _client.AcquireTokenSilent(AuthConfig.MicrosoftScopes, _account).ExecuteAsync()).AccessToken;
        }
        catch (MsalUiRequiredException)
        {
            return (await _client.AcquireTokenInteractive(AuthConfig.MicrosoftScopes).WithAccount(_account).ExecuteAsync()).AccessToken;
        }
    }

    private async Task OnSignedInAsync(AuthenticationResult result)
    {
        _account = result.Account;
        Email = result.Account.Username;
        try
        {
            using var me = new HttpRequestMessage(HttpMethod.Get, "me?$select=displayName");
            me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", result.AccessToken);
            using var meResponse = await Graph.SendAsync(me);
            if (meResponse.IsSuccessStatusCode)
            {
                using var json = JsonDocument.Parse(await meResponse.Content.ReadAsStringAsync());
                DisplayName = json.RootElement.TryGetProperty("displayName", out var name) ? name.GetString() : null;
            }

            using var photo = new HttpRequestMessage(HttpMethod.Get, "me/photo/$value");
            photo.Headers.Authorization = new AuthenticationHeaderValue("Bearer", result.AccessToken);
            using var photoResponse = await Graph.SendAsync(photo);
            Photo = photoResponse.IsSuccessStatusCode ? await photoResponse.Content.ReadAsByteArrayAsync() : null;
        }
        catch (HttpRequestException)
        {
            // Offline: keep the account and show the username until the profile can be fetched.
        }
        DisplayName ??= Email;
    }
}
