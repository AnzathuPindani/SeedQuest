using System.Text.Json;
using System.Text.Json.Serialization;

namespace StreakUp.Core.Storage;

public sealed record SnapshotHabit(
    Guid Id,
    string Name,
    WeekDays Schedule,
    DateOnly StartDate,
    int? DurationMinutes,
    int? GoalDays,
    TimeOnly? ReminderTime);

public sealed record SnapshotCompletion(Guid HabitId, DateOnly Date);

/// <summary>
/// A complete copy of the user's habits and history, used for cloud backup and sync.
/// Fields from older or newer versions (such as crops) are ignored when reading.
/// </summary>
public sealed record Snapshot(
    int Version,
    DateTimeOffset SavedAt,
    string Device,
    IReadOnlyList<SnapshotHabit> Habits,
    IReadOnlyList<SnapshotCompletion> Completions)
{
    public const int CurrentVersion = 2;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Snapshot FromJson(string json) =>
        JsonSerializer.Deserialize<Snapshot>(json, Json) ?? throw new InvalidDataException("Empty backup.");

    /// <summary>True when both copies hold the same habits and check-ins (timestamps aside).</summary>
    public bool SameContentAs(Snapshot other) =>
        Habits.OrderBy(h => h.Id).SequenceEqual(other.Habits.OrderBy(h => h.Id))
        && Completions.OrderBy(c => c.HabitId).ThenBy(c => c.Date)
            .SequenceEqual(other.Completions.OrderBy(c => c.HabitId).ThenBy(c => c.Date));
}
