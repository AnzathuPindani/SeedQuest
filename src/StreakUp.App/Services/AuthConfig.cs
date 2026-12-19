namespace StreakUp.App.Services;

/// <summary>
/// Sign-in settings. A provider whose client ID is empty has its sign-in hidden. Step-by-step setup: README.md.
/// The IDs come from AuthConfig.Local.cs, which isn't committed; without it the app builds with sign-in turned off.
/// Use the same Entra registration and the same Google Cloud project for the Android app later, so the phone sees
/// the same backups.
/// </summary>
public static partial class AuthConfig
{
    private static readonly string _microsoftClientId = "";
    private static readonly string _googleClientId = "";

    // Google issues desktop clients a "client secret" that it documents as not confidential (it ships inside the app);
    // PKCE and the loopback redirect protect sign-in. It's still kept out of the repository.
    private static readonly string _googleClientSecret = "";

    static AuthConfig() => ApplyLocal(ref _microsoftClientId, ref _googleClientId, ref _googleClientSecret);

    /// <summary>Implemented in AuthConfig.Local.cs when present.</summary>
    static partial void ApplyLocal(ref string microsoftClientId, ref string googleClientId, ref string googleClientSecret);

    // Microsoft Entra app registration (personal and work/school accounts).
    public static string MicrosoftClientId => _microsoftClientId;
    public const string MicrosoftAuthority = "https://login.microsoftonline.com/common";
    public static readonly string[] MicrosoftScopes = ["User.Read", "Files.ReadWrite.AppFolder"];

    public static string GoogleClientId => _googleClientId;
    public static string GoogleClientSecret => _googleClientSecret;
    public const string GoogleScopes = "openid email profile https://www.googleapis.com/auth/drive.appdata";

    public static bool MicrosoftConfigured => !string.IsNullOrWhiteSpace(MicrosoftClientId);
    public static bool GoogleConfigured => !string.IsNullOrWhiteSpace(GoogleClientId);
}