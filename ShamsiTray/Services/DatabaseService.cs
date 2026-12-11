using Microsoft.Data.Sqlite;
using ShamsiTray.Models;
using Windows.Storage;

namespace ShamsiTray.Services;

public sealed class DatabaseService
{
    private readonly string _connectionString;

    public DatabaseService()
    {
        string folder;
        try
        {
            folder = ApplicationData.Current.LocalFolder.Path;
        }
        catch
        {
            folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ShamsiTray");
        }

        Directory.CreateDirectory(folder);
        string dbPath = Path.Combine(folder, "shamsitray.db");
        _connectionString = $"Data Source={dbPath}";

        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS UserNotes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                DateKey TEXT NOT NULL,
                Text TEXT NOT NULL,
                CreatedAtUtc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_UserNotes_DateKey ON UserNotes(DateKey);

            CREATE TABLE IF NOT EXISTS EventsCache (
                Year INTEGER NOT NULL,
                Month INTEGER NOT NULL,
                Day INTEGER NOT NULL,
                Title TEXT NOT NULL,
                IsHoliday INTEGER NOT NULL,
                CalendarType TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_EventsCache_YM ON EventsCache(Year, Month);

            CREATE TABLE IF NOT EXISTS CacheMetadata (
                Year INTEGER NOT NULL,
                Month INTEGER NOT NULL,
                LastUpdatedUtc TEXT NOT NULL,
                PRIMARY KEY (Year, Month)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public List<UserNoteItem> GetNotesForDate(string dateKey)
    {
        var list = new List<UserNoteItem>();
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, DateKey, Text, CreatedAtUtc FROM UserNotes WHERE DateKey = $key ORDER BY Id ASC;";
        cmd.Parameters.AddWithValue("$key", dateKey);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new UserNoteItem
            {
                Id = reader.GetInt64(0),
                DateKey = reader.GetString(1),
                Text = reader.GetString(2),
                CreatedAtUtc = reader.GetString(3)
            });
        }
        return list;
    }

    public HashSet<string> GetNoteDateKeysForMonth(int jalaliYear, int jalaliMonth)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        string prefix = $"{jalaliYear:0000}-{jalaliMonth:00}-";

        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT DateKey FROM UserNotes WHERE DateKey LIKE $prefix;";
        cmd.Parameters.AddWithValue("$prefix", prefix + "%");

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(reader.GetString(0));
        }
        return result;
    }

    public UserNoteItem AddNote(string dateKey, string text)
    {
        string nowUtc = DateTime.UtcNow.ToString("O");
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO UserNotes (DateKey, Text, CreatedAtUtc)
            VALUES ($key, $text, $created);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$key", dateKey);
        cmd.Parameters.AddWithValue("$text", text.Trim());
        cmd.Parameters.AddWithValue("$created", nowUtc);

        long id = (long)(cmd.ExecuteScalar() ?? 0L);
        return new UserNoteItem
        {
            Id = id,
            DateKey = dateKey,
            Text = text.Trim(),
            CreatedAtUtc = nowUtc
        };
    }

    public void DeleteNote(long id)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM UserNotes WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public List<CalendarEventItem> GetCachedEventsForMonth(int year, int month)
    {
        var list = new List<CalendarEventItem>();
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Year, Month, Day, Title, IsHoliday, CalendarType
            FROM EventsCache
            WHERE Year = $y AND Month = $m
            ORDER BY Day ASC, IsHoliday DESC;
            """;
        cmd.Parameters.AddWithValue("$y", year);
        cmd.Parameters.AddWithValue("$m", month);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new CalendarEventItem
            {
                Year = reader.GetInt32(0),
                Month = reader.GetInt32(1),
                Day = reader.GetInt32(2),
                Title = reader.GetString(3),
                IsHoliday = reader.GetInt32(4) == 1,
                CalendarType = reader.GetString(5)
            });
        }
        return list;
    }

    public DateTime? GetCacheLastUpdatedUtc(int year, int month)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT LastUpdatedUtc FROM CacheMetadata WHERE Year = $y AND Month = $m;";
        cmd.Parameters.AddWithValue("$y", year);
        cmd.Parameters.AddWithValue("$m", month);

        var scalar = cmd.ExecuteScalar() as string;
        if (!string.IsNullOrWhiteSpace(scalar) && DateTime.TryParse(scalar, out var dt))
        {
            return dt.ToUniversalTime();
        }
        return null;
    }

    public void SaveMonthEvents(int year, int month, IReadOnlyList<CalendarEventItem> events)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var tx = conn.BeginTransaction();

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM EventsCache WHERE Year = $y AND Month = $m;";
            del.Parameters.AddWithValue("$y", year);
            del.Parameters.AddWithValue("$m", month);
            del.ExecuteNonQuery();
        }

        using (var ins = conn.CreateCommand())
        {
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO EventsCache (Year, Month, Day, Title, IsHoliday, CalendarType)
                VALUES ($y, $m, $d, $title, $hol, $type);
                """;
            var pY = ins.Parameters.Add("$y", SqliteType.Integer);
            var pM = ins.Parameters.Add("$m", SqliteType.Integer);
            var pD = ins.Parameters.Add("$d", SqliteType.Integer);
            var pTitle = ins.Parameters.Add("$title", SqliteType.Text);
            var pHol = ins.Parameters.Add("$hol", SqliteType.Integer);
            var pType = ins.Parameters.Add("$type", SqliteType.Text);

            foreach (var ev in events)
            {
                pY.Value = year;
                pM.Value = month;
                pD.Value = ev.Day;
                pTitle.Value = ev.Title;
                pHol.Value = ev.IsHoliday ? 1 : 0;
                pType.Value = ev.CalendarType;
                ins.ExecuteNonQuery();
            }
        }

        using (var meta = conn.CreateCommand())
        {
            meta.Transaction = tx;
            meta.CommandText = """
                INSERT INTO CacheMetadata (Year, Month, LastUpdatedUtc)
                VALUES ($y, $m, $ts)
                ON CONFLICT(Year, Month) DO UPDATE SET LastUpdatedUtc = excluded.LastUpdatedUtc;
                """;
            meta.Parameters.AddWithValue("$y", year);
            meta.Parameters.AddWithValue("$m", month);
            meta.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
            meta.ExecuteNonQuery();
        }

        tx.Commit();
    }
}
