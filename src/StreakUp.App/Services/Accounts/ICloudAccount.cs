namespace StreakUp.App.Services.Accounts;

public enum CloudProvider { None, Microsoft, Google }

/// <summary>
/// A sign-in provider that also stores the user's backup file in their own cloud storage.
/// Only one is signed in at a time.
/// </summary>
public interface ICloudAccount
{
    CloudProvider Provider { get; }

    /// <summary>"Microsoft" or "Google".</summary>
    string ProviderName { get; }

    /// <summary>Where backups go, e.g. "OneDrive" or "Google Drive".</summary>
    string StorageName { get; }

    /// <summary>False until a client ID is set in <see cref="AuthConfig"/>.</summary>
    bool IsConfigured { get; }

    bool IsSignedIn { get; }
    string? DisplayName { get; }
    string? Email { get; }
    byte[]? Photo { get; }

    /// <summary>Resumes the previous session without any prompt. Returns false if the user must sign in again.</summary>
    Task<bool> RestoreAsync();

    Task SignInAsync();

    Task SignOutAsync();

    /// <summary>The backup file's contents, or null if there's no backup yet.</summary>
    Task<string?> DownloadBackupAsync();

    Task UploadBackupAsync(string json);
}
