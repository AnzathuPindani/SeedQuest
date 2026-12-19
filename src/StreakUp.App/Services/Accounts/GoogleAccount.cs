using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StreakUp.Core.Auth;

namespace StreakUp.App.Services.Accounts;

/// <summary>
/// Google sign-in in the user's default browser (Google doesn't allow embedded sign-in windows), returning to
/// StreakUp through a one-time loopback redirect with PKCE. Backups go to Google Drive's hidden app data folder,
/// which only StreakUp can see. The refresh token is encrypted with Windows DPAPI for this Windows user.
/// </summary>
public sealed class GoogleAccount : ICloudAccount
{
    private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";
    private const string UserInfoEndpoint = "https://openidconnect.googleapis.com/v1/userinfo";
    private const string BackupName = "streakup-backup.json";
    private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);
    private static readonly HttpClient Http = new();

    private readonly string _tokenFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreakUp", "google.token");

    private string? _refreshToken;
    private string? _accessToken;
    private DateTimeOffset _accessExpires;
    private string? _backupFileId;

    public CloudProvider Provider => CloudProvider.Google;
    public string ProviderName => "Google";
    public string StorageName => "Google Drive";
    public bool IsConfigured => AuthConfig.GoogleConfigured;
    public bool IsSignedIn => _refreshToken is not null;
    public string? DisplayName { get; private set; }
    public string? Email { get; private set; }
    public byte[]? Photo { get; private set; }

    public async Task<bool> RestoreAsync()
    {
        if (!IsConfigured || !File.Exists(_tokenFile)) return false;
        try
        {
            _refreshToken = Encoding.UTF8.GetString(
                ProtectedData.Unprotect(await File.ReadAllBytesAsync(_tokenFile), null, DataProtectionScope.CurrentUser));
            await RefreshAsync();
            await LoadProfileAsync();
            return true;
        }
        catch (Exception ex) when (ex is CryptographicException or AuthorizationException or HttpRequestException or IOException)
        {
            _refreshToken = null;
            return false;
        }
    }

    public async Task SignInAsync()
    {
        if (!IsConfigured) throw new InvalidOperationException("Google sign-in isn't set up in this build.");

        using var receiver = new LoopbackReceiver();
        var verifier = Pkce.NewVerifier();
        var state = Pkce.NewState();
        var url = $"{AuthEndpoint}?client_id={Uri.EscapeDataString(AuthConfig.GoogleClientId)}" +
                  $"&redirect_uri={Uri.EscapeDataString(receiver.RedirectUri)}&response_type=code" +
                  $"&scope={Uri.EscapeDataString(AuthConfig.GoogleScopes)}" +
                  $"&code_challenge={Pkce.Challenge(verifier)}&code_challenge_method=S256" +
                  $"&state={state}&access_type=offline&prompt=select_account%20consent";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        using var timeout = new CancellationTokenSource(SignInTimeout);
        string code;
        try
        {
            code = await receiver.WaitForCodeAsync(state, Page("You're signed in", "You can close this tab and go back to SeedQuest."),
                Page("Sign-in didn't finish", "Go back to SeedQuest and try again."), timeout.Token);
        }
        catch (OperationCanceledException)
        {
            throw new AuthorizationException("Sign-in timed out. Please try again.", cancelled: true);
        }

        var tokens = await PostTokenAsync(new()
        {
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["redirect_uri"] = receiver.RedirectUri,
            ["grant_type"] = "authorization_code",
        });
        // Google lets people untick the Drive permission on its consent screen; without it backups can't work.
        var granted = tokens.TryGetProperty("scope", out var scope) ? scope.GetString() ?? "" : "";
        if (!granted.Contains("drive.appdata", StringComparison.Ordinal))
        {
            if (tokens.TryGetProperty("access_token", out var unused) && unused.GetString() is { } token)
            {
                try { using var _ = await Http.PostAsync(RevokeEndpoint, new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token })); }
                catch (HttpRequestException) { }
            }
            throw new AuthorizationException(
                "SeedQuest needs permission to keep its backup in your Google Drive. Sign in again and tick the Google Drive box on Google's screen.");
        }

        _refreshToken = tokens.GetProperty("refresh_token").GetString();
        SaveRefreshToken();
        await LoadProfileAsync();
    }

    public async Task SignOutAsync()
    {
        if (_refreshToken is { } token)
        {
            try
            {
                using var _ = await Http.PostAsync(RevokeEndpoint, new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }));
            }
            catch (HttpRequestException)
            {
                // Offline: forget it locally anyway. The user can also remove access at myaccount.google.com.
            }
        }
        File.Delete(_tokenFile);
        _refreshToken = _accessToken = _backupFileId = null;
        DisplayName = Email = null;
        Photo = null;
    }

    public async Task<string?> DownloadBackupAsync()
    {
        var id = await FindBackupAsync();
        if (id is null) return null;
        using var response = await SendAsync(HttpMethod.Get, $"https://www.googleapis.com/drive/v3/files/{id}?alt=media");
        await EnsureDriveOkAsync(response);
        return await response.Content.ReadAsStringAsync();
    }

    public async Task UploadBackupAsync(string json)
    {
        var id = await FindBackupAsync();
        if (id is not null)
        {
            using var update = await SendAsync(HttpMethod.Patch,
                $"https://www.googleapis.com/upload/drive/v3/files/{id}?uploadType=media",
                new StringContent(json, Encoding.UTF8, "application/json"));
            await EnsureDriveOkAsync(update);
            return;
        }

        var metadata = JsonSerializer.Serialize(new { name = BackupName, parents = new[] { "appDataFolder" } });
        var body = new MultipartContent("related")
        {
            new StringContent(metadata, Encoding.UTF8, "application/json"),
            new StringContent(json, Encoding.UTF8, "application/json"),
        };
        using var create = await SendAsync(HttpMethod.Post,
            "https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart&fields=id", body);
        await EnsureDriveOkAsync(create);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        _backupFileId = created.RootElement.GetProperty("id").GetString();
    }

    private async Task<string?> FindBackupAsync()
    {
        if (_backupFileId is not null) return _backupFileId;
        var q = Uri.EscapeDataString($"name = '{BackupName}' and trashed = false");
        using var response = await SendAsync(HttpMethod.Get,
            $"https://www.googleapis.com/drive/v3/files?spaces=appDataFolder&q={q}&fields=files(id)&orderBy=modifiedTime desc");
        await EnsureDriveOkAsync(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var files = json.RootElement.GetProperty("files");
        return _backupFileId = files.GetArrayLength() > 0 ? files[0].GetProperty("id").GetString() : null;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, HttpContent? content = null)
    {
        if (_accessToken is null || DateTimeOffset.UtcNow >= _accessExpires) await RefreshAsync();
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        return await Http.SendAsync(request);
    }

    private async Task RefreshAsync()
    {
        if (_refreshToken is null) throw new InvalidOperationException("Not signed in.");
        await PostTokenAsync(new() { ["refresh_token"] = _refreshToken, ["grant_type"] = "refresh_token" });
    }

    private async Task<JsonElement> PostTokenAsync(Dictionary<string, string> form)
    {
        form["client_id"] = AuthConfig.GoogleClientId;
        if (!string.IsNullOrEmpty(AuthConfig.GoogleClientSecret)) form["client_secret"] = AuthConfig.GoogleClientSecret;

        using var response = await Http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form));
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new AuthorizationException(text.Contains("invalid_grant", StringComparison.Ordinal)
                ? "Google sign-in has expired. Please sign in again."
                : $"Google sign-in failed ({(int)response.StatusCode}).");
        }

        var json = JsonDocument.Parse(text).RootElement.Clone();
        _accessToken = json.GetProperty("access_token").GetString();
        _accessExpires = DateTimeOffset.UtcNow.AddSeconds(json.GetProperty("expires_in").GetInt32() - 60);
        return json;
    }

    private async Task LoadProfileAsync()
    {
        try
        {
            using var response = await SendAsync(HttpMethod.Get, UserInfoEndpoint);
            if (!response.IsSuccessStatusCode) return;
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;
            DisplayName = root.TryGetProperty("name", out var name) ? name.GetString() : null;
            Email = root.TryGetProperty("email", out var email) ? email.GetString() : null;
            if (root.TryGetProperty("picture", out var picture) && picture.GetString() is { } pictureUrl)
            {
                Photo = await Http.GetByteArrayAsync(pictureUrl);
            }
        }
        catch (HttpRequestException)
        {
            // Offline: stay signed in and fill the profile next time.
        }
        DisplayName ??= Email ?? "Google account";
    }

    private void SaveRefreshToken()
    {
        if (_refreshToken is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(_tokenFile)!);
        File.WriteAllBytes(_tokenFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(_refreshToken), null, DataProtectionScope.CurrentUser));
    }

    /// <summary>Turns a Drive error into a message that says what to do, using Google's own reason code.</summary>
    private static async Task EnsureDriveOkAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;

        var body = await response.Content.ReadAsStringAsync();
        string reason = "", message = "";
        try
        {
            using var json = JsonDocument.Parse(body);
            var error = json.RootElement.GetProperty("error");
            message = error.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
            if (error.TryGetProperty("errors", out var errors) && errors.GetArrayLength() > 0
                && errors[0].TryGetProperty("reason", out var r))
            {
                reason = r.GetString() ?? "";
            }
        }
        catch (JsonException)
        {
            // Not a Google JSON error; fall through to the status code.
        }

        var advice = reason switch
        {
            "accessNotConfigured" => "The Google Drive API isn't turned on for this app's Google Cloud project.",
            "insufficientPermissions" or "insufficientScopes" =>
                "Google Drive access wasn't allowed. Sign out, sign in again and tick the Google Drive box on Google's screen.",
            "storageQuotaExceeded" => "Your Google Drive is full.",
            _ => message,
        };
        throw new HttpRequestException($"Google Drive said no ({(int)response.StatusCode} {reason}). {advice}".Trim(), null, response.StatusCode);
    }

    private static string Page(string title, string text) =>
        $"""
        <!doctype html><html><head><meta charset="utf-8"><title>SeedQuest</title></head>
        <body style="font-family:Segoe UI,sans-serif;background:#F5EFE0;color:#1F3D2B;display:grid;place-items:center;height:90vh">
        <div style="text-align:center"><h1 style="font-size:24px">{title}</h1><p>{text}</p></div></body></html>
        """;
}
