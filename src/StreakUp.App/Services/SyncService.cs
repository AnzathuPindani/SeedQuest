using StreakUp.App.Services.Accounts;
using StreakUp.Core.Storage;

namespace StreakUp.App.Services;

public enum SyncOutcome { NotSignedIn, UpToDate, Uploaded, Downloaded, Conflict, Failed }

/// <summary>
/// Keeps a copy of the user's habits in their own OneDrive or Google Drive, so they follow them to another
/// device. There is no StreakUp server: the backup lives only in the user's own cloud storage.
/// </summary>
public sealed class SyncService
{
    private const string LastSyncedKey = "last_synced";
    private static readonly TimeSpan UploadDelay = TimeSpan.FromSeconds(4);

    public static SyncService Current { get; } = new();

    private readonly AccountManager _accounts = AccountManager.Current;
    private readonly AppState _state = AppState.Current;
    private CancellationTokenSource? _pendingUpload;
    private bool _applyingRemote;

    public event Action? StatusChanged;

    public string Status { get; private set; } = "Not backed up yet";

    /// <summary>The cloud copy that clashed with local changes, awaiting the user's choice.</summary>
    public Snapshot? PendingConflict { get; private set; }

    private DateTimeOffset? LastSynced =>
        DateTimeOffset.TryParse(_state.Store.GetSetting(LastSyncedKey), out var t) ? t : null;

    public void Initialize()
    {
        _state.Changed += ScheduleUpload;
        _accounts.Changed += () =>
        {
            // A different account means a different backup; compare from scratch next time.
            if (_accounts.Active is null) _state.Store.SetSetting(LastSyncedKey, "");
            UpdateStatusFromLastSync();
        };
        UpdateStatusFromLastSync();
    }

    /// <summary>
    /// Compares this PC with the cloud copy after sign-in or on startup.
    /// If only one side changed since the last sync, that side wins quietly; if both did, the user decides.
    /// </summary>
    public async Task<SyncOutcome> SyncAsync()
    {
        if (_accounts.Active is not { } account) return SyncOutcome.NotSignedIn;

        try
        {
            SetStatus($"Checking {account.StorageName}…");
            var remote = await DownloadAsync(account);
            var local = _state.Store.Export(Environment.MachineName);

            if (remote is null)
            {
                return local.Habits.Count == 0 ? Done(SyncOutcome.UpToDate, null) : await UploadAsync();
            }

            if (remote.SameContentAs(local)) return Done(SyncOutcome.UpToDate, remote.SavedAt);

            var lastSynced = LastSynced;
            var localChanged = lastSynced is null || (_state.LastChange ?? DateTimeOffset.MinValue) > lastSynced;
            var remoteChanged = lastSynced is null || remote.SavedAt > lastSynced;

            if (local.Habits.Count == 0 || (remoteChanged && !localChanged))
            {
                ApplyRemote(remote);
                return Done(SyncOutcome.Downloaded, remote.SavedAt);
            }

            if (localChanged && !remoteChanged) return await UploadAsync();

            PendingConflict = remote;
            SetStatus($"Changes on this PC and on {remote.Device}. Choose which to keep.");
            return SyncOutcome.Conflict;
        }
        catch (Exception ex) when (IsCloudError(ex))
        {
            SetStatus($"Couldn't reach {account.StorageName}. Your habits are safe on this PC. ({ex.Message})");
            return SyncOutcome.Failed;
        }
    }

    public async Task ResolveConflictAsync(bool keepRemote)
    {
        var remote = PendingConflict;
        PendingConflict = null;
        if (remote is null) return;

        if (keepRemote)
        {
            ApplyRemote(remote);
            Done(SyncOutcome.Downloaded, remote.SavedAt);
        }
        else
        {
            await UploadAsync();
        }
    }

    public async Task<SyncOutcome> UploadAsync()
    {
        if (_accounts.Active is not { } account) return SyncOutcome.NotSignedIn;

        try
        {
            SetStatus("Backing up…");
            var snapshot = _state.Store.Export(Environment.MachineName);
            await account.UploadBackupAsync(snapshot.ToJson());
            return Done(SyncOutcome.Uploaded, snapshot.SavedAt);
        }
        catch (Exception ex) when (IsCloudError(ex))
        {
            SetStatus($"Backup failed. SeedQuest will try again after your next change. ({ex.Message})");
            return SyncOutcome.Failed;
        }
    }

    /// <summary>Restores from the cloud on request, replacing this PC's habits.</summary>
    public async Task<bool> RestoreAsync()
    {
        if (_accounts.Active is not { } account) return false;
        var remote = await DownloadAsync(account);
        if (remote is null)
        {
            SetStatus($"There's no SeedQuest backup in your {account.StorageName} yet.");
            return false;
        }
        ApplyRemote(remote);
        Done(SyncOutcome.Downloaded, remote.SavedAt);
        return true;
    }

    private static async Task<Snapshot?> DownloadAsync(ICloudAccount account) =>
        await account.DownloadBackupAsync() is { } json ? Snapshot.FromJson(json) : null;

    private void ApplyRemote(Snapshot remote)
    {
        _applyingRemote = true;
        try
        {
            _state.ApplySnapshot(remote);
        }
        finally
        {
            _applyingRemote = false;
        }
    }

    /// <summary>Debounced: several quick check-ins become one upload.</summary>
    private void ScheduleUpload()
    {
        if (_applyingRemote || _accounts.Active is null || PendingConflict is not null) return;

        _pendingUpload?.Cancel();
        var cts = _pendingUpload = new CancellationTokenSource();
        _ = Task.Delay(UploadDelay, cts.Token).ContinueWith(
            async t =>
            {
                if (!t.IsCanceled) await UploadAsync();
            },
            TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static bool IsCloudError(Exception ex) => ex is HttpRequestException or InvalidDataException
        or System.Text.Json.JsonException or Microsoft.Identity.Client.MsalException
        or Core.Auth.AuthorizationException or InvalidOperationException;

    private SyncOutcome Done(SyncOutcome outcome, DateTimeOffset? syncedAt)
    {
        if (syncedAt is { } at) _state.Store.SetSetting(LastSyncedKey, at.ToString("O"));
        UpdateStatusFromLastSync();
        return outcome;
    }

    private void UpdateStatusFromLastSync()
    {
        var storage = _accounts.Active?.StorageName ?? "the cloud";
        SetStatus(LastSynced is { } at
            ? $"Backed up to {storage} {at.LocalDateTime:d MMM, HH:mm}"
            : "Not backed up yet");
    }

    private void SetStatus(string status)
    {
        Status = status;
        StatusChanged?.Invoke();
    }
}
