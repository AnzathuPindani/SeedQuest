# SeedQuest by Akholo Farms

A native Windows habit tracker with RPG-style streaks, XP, levels and badges. Personal and offline-first.

The source folders and code namespaces are still called `StreakUp` (the app's working name), and so is the data folder `%LOCALAPPDATA%\StreakUp`, so existing habits, reminders and sign-ins carry over.

## Brand

The UI follows the Akholo Farms Brand Guidelines v1.0:

- **Colours** ([Tokens.xaml](src/StreakUp.App/Themes/Tokens.xaml)): Cream and Forest base, Deep Green for actions, Leaf green for done days, Rice Gold for XP and badges, Tomato only for missed days. Dark theme uses Forest surfaces with Rice Gold actions.
- **Type**: Poppins (bundled under the SIL Open Font License, see `Assets/Fonts/OFL.txt`). ExtraBold for headlines, SemiBold for card titles, Medium for labels.
- **Mark**: the Akholo Farm monoline icon ("Official - Monoline Badge" set, "icon - dark on light": the circle, sun, wheat and field rows, on Cream), copied unaltered from the master files into `Assets/Brand` (`AkholoFarmIcon.png`/`.svg`). `AppTile.png` (256 px) and `AppIcon.ico` (16–256 px) are resized from the same image; they're used for the title bar, window, taskbar, installer and notifications. The full badge with the "AKHOLO FARM / FARM TO SERVE" lettering isn't used inside the app, because the text can't be read at these small sizes.

## Features

- **Menu**: Today, My habits, Badges, Settings (Ctrl+1–4, Ctrl+N for a new habit), plus account and level cards.
- **Habits**: name, how long each session takes (pick or type, e.g. "25" or "1.5 h"), which days, how long to keep it up (ongoing or 7–100 days), and an optional reminder time.
- **Today**: check off missions, see streak, level, calendar (sprouts on done days), consistency, badges and rain days.
- **Rain days** (streak freezes): earn one for every 7 full days in a row (hold up to 2). A missed day spends one automatically, so the streak survives.
- **Reminders**: scheduled with Windows a week ahead, so they appear even when SeedQuest is closed. Each has **Done** and **Open SeedQuest** buttons. Ticking a habit removes that day's reminder. On/off and a test reminder are in Settings.
- **Welcome**: first launch explains SeedQuest and helps add a first habit (or load sample data, or skip).
- **Catch-up**: forgot to tick? The Missions card has Today / Yesterday / the day before. Older days are locked so streaks stay honest.
- **Focus timer**: the play button on today's missions starts a session as long as the habit (25 min if it has no set time). A bar floats over every page with pause and stop; when it ends the habit is ticked and a notification says so. It counts to an end time, so sleep doesn't throw it off.
- **Start with Windows**: optional, in Settings, with "Start minimised". Uses the per-user Run key (no admin).
- **Accessibility**: drawn controls (days, rings, badges) have screen-reader names such as "Tuesday 15 December, done" or "Completed 86%"; high-contrast themes use the system colours; text colours meet WCAG AA (4.5:1).
- **Responsive layout**: below 1000 px the side menu shrinks to icons; below 900 px Today becomes a single column. Minimum window 500 × 560.
- **Single instance**: launching SeedQuest again brings the open window to the front instead of starting a second copy.
- **Sign-in (optional)**: Continue with Microsoft or Continue with Google. Habits are backed up to the user's own OneDrive app folder or Google Drive app data folder, and restored on another PC. If both copies changed, SeedQuest asks which to keep.
- **Storage**: SQLite at `%LOCALAPPDATA%\StreakUp\streakup.db`. Settings can load sample history or erase everything. Crashes are logged to `crash.log` in the same folder.

## Setting up sign-in

Sign-in buttons only appear once a client ID is set. Put the IDs in `src/StreakUp.App/Services/AuthConfig.Local.cs`, which git ignores so they never reach the repository:

```csharp
namespace StreakUp.App.Services;

public static partial class AuthConfig
{
    static partial void ApplyLocal(ref string microsoftClientId, ref string googleClientId, ref string googleClientSecret)
    {
        googleClientId = "<Google client ID>";
        googleClientSecret = "<Google client secret>";
        // microsoftClientId = "<Entra application (client) ID>";
    }
}
```

Without this file the app still builds and runs, with sign-in hidden. Use the same Microsoft registration and Google project for the future Android app so it sees the same backups.

### Microsoft (about 5 minutes)

1. Go to [Microsoft Entra admin center](https://entra.microsoft.com) → **App registrations** → **New registration**.
2. Name: `SeedQuest`. Supported account types: **Accounts in any organizational directory and personal Microsoft accounts**.
3. Redirect URI: platform **Public client/native (mobile & desktop)**, value `ms-appx-web://microsoft.aad.brokerplugin/<Application (client) ID>` (add it after registering, once you know the ID).
4. **API permissions** → Microsoft Graph → Delegated: `User.Read`, `Files.ReadWrite.AppFolder`.
5. Copy the **Application (client) ID** into `microsoftClientId` in `AuthConfig.Local.cs`.

### Google (about 10 minutes)

1. In [Google Cloud console](https://console.cloud.google.com), create a project (e.g. "Akholo Farms SeedQuest").
2. **APIs & Services → Library**: enable the **Google Drive API**.
3. **OAuth consent screen**: External, app name "SeedQuest", Akholo Farms support email and logo. Scopes: `openid`, `email`, `profile`, `.../auth/drive.appdata`. While in Testing, add your Google accounts as test users.
4. **Credentials → Create credentials → OAuth client ID**, type **Desktop app**.
5. Copy the client ID and client secret into `googleClientId` and `googleClientSecret` in `AuthConfig.Local.cs`. Google documents desktop secrets as not confidential; PKCE protects the sign-in.
6. Before release, publish the consent screen. `drive.appdata` is a non-sensitive scope, so it doesn't need Google's security assessment.

## Projects

| Project | What it is |
|---|---|
| `src/StreakUp.Core` | Plain .NET streak engine: schedules, streaks, freezes, XP, levels, badges. No UI dependencies. |
| `src/StreakUp.App` | WinUI 3 app (Windows App SDK). Custom design tokens and controls: `DayCell` (sprout, rain and missed states), `RingGauge`, `ShieldBadge`. |
| `tests/StreakUp.Core.Tests` | xUnit v3 tests for the engine. |

## Build and run

Requires the .NET 10 SDK on Windows 10 1809 or later.

```powershell
dotnet test --project tests\StreakUp.Core.Tests
dotnet build src\StreakUp.App
.\src\StreakUp.App\bin\x64\Debug\net10.0-windows10.0.19041.0\win-x64\SeedQuest.exe
```

The app runs unpackaged for now; MSIX packaging for the Store comes next.

## Downloads for the website

```powershell
powershell -ExecutionPolicy Bypass -File build-installer.ps1
```

This produces two files in `dist\` (the version comes from `<Version>` in `StreakUp.App.csproj`):

- `SeedQuest-<version>-win-x64.msi`: per-user installer with no admin prompt. It installs to `%LOCALAPPDATA%\Programs\SeedQuest` and adds a Start menu shortcut. A newer MSI upgrades an older one in place. Uninstalling leaves habits in `%LOCALAPPDATA%\StreakUp`.
- `SeedQuest-<version>-win-x64.zip`: portable copy; unzip anywhere and run `SeedQuest.exe`.

Both bundle .NET and the Windows App SDK, so nothing else needs installing. The installer is defined in `installer\SeedQuest.wxs` and built with WiX Toolset 5 (a local .NET tool, see `dotnet-tools.json`). Keep its `UpgradeCode` unchanged across releases.

The files aren't code-signed yet, so Windows SmartScreen shows "Windows protected your PC" until the publisher builds reputation or the files are signed.

## Streak rules

- Completion events are the source of truth; streaks, XP and badges are recomputed from them.
- Each habit follows its own schedule. Unscheduled days are rest days and never break a streak.
- The headline streak counts a day when every habit scheduled that day is done.
- Today stays "open" until the day ends, so an unfinished today never breaks the streak.
- A streak freeze bridges a missed day without adding to the count. Freezes are earned (1 per 7 full days in a row, max 2 held) and spent automatically; today never spends one.
- Check-ins before 4 am count towards the previous day.
- XP per check-in comes from the session length (10 / 15 / 20 / 30 XP), plus 30 XP for a perfect day.
- XP milestones and badges are based on the best streak ever, so missing a day never takes them away.
- Ranks: Seedling, Grower, Farmhand, Farmer, Master Farmer, Akholo Legend.
- Badges: First Sprout (1 day), Taking Root (7), Green Thumb (14), Deep Roots (30), Evergreen (60), Baobab (100).
- Only today and the two days before can be ticked or unticked.