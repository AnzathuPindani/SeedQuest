using System.Globalization;
using Microsoft.Data.Sqlite;

namespace StreakUp.Core.Storage;

/// <summary>Local SQLite storage for habits, completion history and settings.</summary>
public sealed class HabitStore
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string TimeFormat = "HH:mm";
    private readonly string _connectionString;

    public HabitStore(string databasePath)
    {
        DatabasePath = databasePath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString();
        Execute("""
            CREATE TABLE IF NOT EXISTS habits (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                schedule INTEGER NOT NULL,
                start_date TEXT NOT NULL,
                duration_minutes INTEGER NULL,
                goal_days INTEGER NULL,
                sort_order INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS completions (
                habit_id TEXT NOT NULL REFERENCES habits(id) ON DELETE CASCADE,
                date TEXT NOT NULL,
                completed_at TEXT NOT NULL,
                PRIMARY KEY (habit_id, date)
            );
            CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            """);
        Migrate();
    }

    public string DatabasePath { get; }

    /// <summary>Brings databases created by earlier versions up to the current schema.</summary>
    private void Migrate()
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('habits') WHERE name = 'reminder_time'";
        if (Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
        {
            cmd.CommandText = "ALTER TABLE habits ADD COLUMN reminder_time TEXT NULL";
            cmd.ExecuteNonQuery();
        }

        // The crop-farming experiment kept harvests in their own table; it's no longer used.
        cmd.CommandText = "DROP TABLE IF EXISTS harvests";
        cmd.ExecuteNonQuery();
    }

    public (List<Habit> Habits, CompletionLog Log) Load()
    {
        using var connection = Open();
        var habits = new List<Habit>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT id, name, schedule, start_date, duration_minutes, goal_days, reminder_time FROM habits ORDER BY sort_order, rowid";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                habits.Add(new Habit(
                    Guid.Parse(r.GetString(0)),
                    r.GetString(1),
                    (WeekDays)r.GetInt32(2),
                    ParseDate(r.GetString(3)),
                    r.IsDBNull(4) ? null : r.GetInt32(4),
                    r.IsDBNull(5) ? null : r.GetInt32(5),
                    r.IsDBNull(6) ? null : TimeOnly.ParseExact(r.GetString(6), TimeFormat, CultureInfo.InvariantCulture)));
            }
        }

        var log = new CompletionLog();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT habit_id, date FROM completions";
            using var r = cmd.ExecuteReader();
            while (r.Read()) log.Set(Guid.Parse(r.GetString(0)), ParseDate(r.GetString(1)), true);
        }

        return (habits, log);
    }

    public void SaveHabit(Habit habit)
    {
        using var connection = Open();
        SaveHabit(connection, null, habit);
    }

    private static void SaveHabit(SqliteConnection connection, SqliteTransaction? tx, Habit habit)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO habits (id, name, schedule, start_date, duration_minutes, goal_days, reminder_time, sort_order)
            VALUES ($id, $name, $schedule, $start, $duration, $goal, $reminder, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM habits))
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name, schedule = excluded.schedule, start_date = excluded.start_date,
                duration_minutes = excluded.duration_minutes, goal_days = excluded.goal_days,
                reminder_time = excluded.reminder_time
            """;
        Add(cmd, "$id", habit.Id.ToString());
        Add(cmd, "$name", habit.Name);
        Add(cmd, "$schedule", (int)habit.Schedule);
        Add(cmd, "$start", FormatDate(habit.StartDate));
        Add(cmd, "$duration", habit.DurationMinutes);
        Add(cmd, "$goal", habit.GoalDays);
        Add(cmd, "$reminder", habit.ReminderTime?.ToString(TimeFormat, CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public void DeleteHabit(Guid id) =>
        Execute("DELETE FROM habits WHERE id = $id", ("$id", id.ToString()));

    public void SetCompletion(Guid habitId, DateOnly date, bool done)
    {
        if (done)
        {
            Execute("INSERT OR IGNORE INTO completions (habit_id, date, completed_at) VALUES ($h, $d, $at)",
                ("$h", habitId.ToString()), ("$d", FormatDate(date)), ("$at", DateTimeOffset.Now.ToString("O")));
        }
        else
        {
            Execute("DELETE FROM completions WHERE habit_id = $h AND date = $d",
                ("$h", habitId.ToString()), ("$d", FormatDate(date)));
        }
    }

    public string? GetSetting(string key)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetSetting(string key, string value) =>
        Execute("INSERT INTO settings (key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value",
            ("$k", key), ("$v", value));

    /// <summary>Removes all habits and history. Settings are kept.</summary>
    public void EraseHistory() => Execute("DELETE FROM completions; DELETE FROM habits;");

    public Snapshot Export(string device)
    {
        var (habits, log) = Load();
        return new Snapshot(
            Snapshot.CurrentVersion,
            DateTimeOffset.Now,
            device,
            habits.Select(h => new SnapshotHabit(h.Id, h.Name, h.Schedule, h.StartDate, h.DurationMinutes, h.GoalDays, h.ReminderTime)).ToList(),
            log.Entries.Select(e => new SnapshotCompletion(e.HabitId, e.Date)).ToList());
    }

    /// <summary>Replaces all habits and history with the snapshot, atomically.</summary>
    public void Import(Snapshot snapshot)
    {
        if (snapshot.Version > Snapshot.CurrentVersion)
        {
            throw new InvalidDataException("This backup was made by a newer version of SeedQuest. Update the app to restore it.");
        }

        using var connection = Open();
        using var tx = connection.BeginTransaction();
        using (var wipe = connection.CreateCommand())
        {
            wipe.Transaction = tx;
            wipe.CommandText = "DELETE FROM completions; DELETE FROM habits;";
            wipe.ExecuteNonQuery();
        }

        foreach (var h in snapshot.Habits)
        {
            SaveHabit(connection, tx, new Habit(h.Id, h.Name, h.Schedule, h.StartDate, h.DurationMinutes, h.GoalDays, h.ReminderTime));
        }

        var known = snapshot.Habits.Select(h => h.Id).ToHashSet();
        foreach (var c in snapshot.Completions.Where(c => known.Contains(c.HabitId)))
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT OR IGNORE INTO completions (habit_id, date, completed_at) VALUES ($h, $d, $at)";
            Add(cmd, "$h", c.HabitId.ToString());
            Add(cmd, "$d", FormatDate(c.Date));
            Add(cmd, "$at", snapshot.SavedAt.ToString("O"));
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) Add(cmd, name, value);
        cmd.ExecuteNonQuery();
    }

    private static void Add(SqliteCommand cmd, string name, object? value) =>
        cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);

    private static string FormatDate(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);
    private static DateOnly ParseDate(string text) => DateOnly.ParseExact(text, DateFormat, CultureInfo.InvariantCulture);
}
