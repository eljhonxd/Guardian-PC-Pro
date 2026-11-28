using System.Security.Cryptography;
using System.Text.Json;
using Guardian.Core;
using Microsoft.Data.Sqlite;

namespace Guardian.Storage;

public sealed partial class LocalStore(string databasePath, IEventEvidenceProtection? evidenceProtection = null)
{
    public const int CurrentSchema = 6;

    private const string EventBytes = "64+length(CAST(source AS BLOB))+length(CAST(application AS BLOB))+" +
        "length(CAST(title AS BLOB))+length(CAST(evidence AS BLOB))";

    private readonly string connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = Path.GetFullPath(databasePath),
        Pooling = false,
        DefaultTimeout = 5
    }.ToString();

    public void Initialize()
    {
        string fullPath = Path.GetFullPath(databasePath);
        LocalPathGuard.ValidateCreation(fullPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        using var connection = Open();
        using var schema = Command(connection, "PRAGMA user_version");
        if (Convert.ToInt32(schema.ExecuteScalar()) > CurrentSchema)
            throw new InvalidDataException("La base se creó con una versión posterior de Guardian. Conserva los datos y usa una versión compatible.");
        using var journal = Command(connection, "PRAGMA journal_mode = WAL");
        journal.ExecuteNonQuery();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS events (
                id INTEGER PRIMARY KEY, observed INTEGER NOT NULL, source TEXT NOT NULL,
                application TEXT NOT NULL, title TEXT NOT NULL, severity INTEGER NOT NULL,
                evidence TEXT NOT NULL, reviewed INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX IF NOT EXISTS ix_events_observed ON events(observed DESC, id DESC);
            CREATE TABLE IF NOT EXISTS settings (id INTEGER PRIMARY KEY CHECK (id=1), value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS watched (
                path TEXT PRIMARY KEY COLLATE NOCASE, threshold REAL NOT NULL, peak INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS folders (path TEXT PRIMARY KEY COLLATE NOCASE);
            CREATE TABLE IF NOT EXISTS audit_scope (
                path TEXT PRIMARY KEY COLLATE NOCASE REFERENCES folders(path) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS connection_references (
                path TEXT PRIMARY KEY COLLATE NOCASE REFERENCES watched(path) ON DELETE CASCADE, payload BLOB NOT NULL
            );
            CREATE TABLE IF NOT EXISTS private_preferences (
                name TEXT PRIMARY KEY, payload BLOB NOT NULL
            );
            CREATE TABLE IF NOT EXISTS integrity (
                path TEXT PRIMARY KEY COLLATE NOCASE REFERENCES watched(path) ON DELETE CASCADE,
                digest TEXT NOT NULL, notified TEXT
            );
            """;
        command.ExecuteNonQuery();
        using var statistics = Command(connection, $$"""
            CREATE TABLE IF NOT EXISTS event_statistics (
                id INTEGER PRIMARY KEY CHECK (id=1), bytes INTEGER NOT NULL, last_id INTEGER NOT NULL
            );
            INSERT INTO event_statistics
            SELECT 1, COALESCE((SELECT SUM({{EventBytes}}) FROM events), 0), COALESCE((SELECT MAX(id) FROM events), 0)
            WHERE NOT EXISTS (SELECT 1 FROM event_statistics WHERE id=1);
            CREATE TRIGGER IF NOT EXISTS event_statistics_insert AFTER INSERT ON events BEGIN
                UPDATE event_statistics
                SET bytes=bytes+({{RowBytes("NEW")}}),last_id=MAX(last_id,NEW.id) WHERE id=1;
            END;
            CREATE TRIGGER IF NOT EXISTS event_statistics_delete AFTER DELETE ON events BEGIN
                UPDATE event_statistics SET bytes=bytes-({{RowBytes("OLD")}}) WHERE id=1;
            END;
            PRAGMA user_version = {{CurrentSchema}};
            """);
        statistics.Transaction = transaction;
        statistics.ExecuteNonQuery();
        transaction.Commit();
    }

    private static string RowBytes(string row) =>
        $"64+length(CAST({row}.source AS BLOB))+length(CAST({row}.application AS BLOB))+" +
        $"length(CAST({row}.title AS BLOB))+length(CAST({row}.evidence AS BLOB))";

    public GuardianSettings LoadSettings()
    {
        using var connection = Open();
        return LoadSettings(connection);
    }

    private static GuardianSettings LoadSettings(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        using var command = Command(connection, "SELECT value FROM settings WHERE id=1");
        command.Transaction = transaction;
        var settings = command.ExecuteScalar() is string json
            ? JsonSerializer.Deserialize<GuardianSettings>(json) ?? throw new InvalidDataException("Configuración inválida.")
            : new GuardianSettings();
        settings.Validate();
        return settings;
    }

    public void SaveSettings(GuardianSettings settings)
    {
        settings.Validate();
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        SaveSettings(connection, transaction, settings);
        transaction.Commit();
    }

    private static void SaveSettings(SqliteConnection connection, SqliteTransaction transaction, GuardianSettings settings)
    {
        using var command = Command(connection, "INSERT INTO settings VALUES (1, $value) ON CONFLICT(id) DO UPDATE SET value=$value",
            ("$value", JsonSerializer.Serialize(settings)));
        command.Transaction = transaction;
        command.ExecuteNonQuery();
        Trim(connection, transaction, settings, DateTimeOffset.UtcNow);
    }

    public void CompleteSetup(GuardianSettings settings, IReadOnlyList<string> applications, IReadOnlyList<string> folders)
    {
        settings.Validate();
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        AddScopes(connection, transaction, applications, "watched", "(path,threshold,peak)", "$path,35,0", 100);
        AddScopes(connection, transaction, folders, "folders", "(path)", "$path", 8);
        SaveSettings(connection, transaction, settings with { SetupCompleted = true });
        transaction.Commit();
    }

    private static void AddScopes(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<string> paths,
        string table, string columns, string values, int limit)
    {
        using var insert = Command(connection, $"""
            INSERT OR IGNORE INTO {table}{columns}
            SELECT {values} WHERE (SELECT COUNT(*) FROM {table}) < $limit
            """, ("$path", ""), ("$limit", limit));
        using var exists = Command(connection, $"SELECT EXISTS(SELECT 1 FROM {table} WHERE path=$path)", ("$path", ""));
        insert.Transaction = transaction;
        exists.Transaction = transaction;
        foreach (string path in paths)
        {
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Las rutas elegidas deben ser absolutas.");
            insert.Parameters["$path"].Value = path;
            if (insert.ExecuteNonQuery() != 0) continue;
            exists.Parameters["$path"].Value = path;
            if (Convert.ToInt32(exists.ExecuteScalar()) == 0)
                throw new InvalidOperationException("La selección supera el máximo de aplicaciones o carpetas.");
        }
    }

    public void Record(IReadOnlyList<SecurityEvent> events, DateTimeOffset now)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        var settings = LoadSettings(connection, transaction);
        InsertEvents(connection, transaction, events, settings.OmitApplicationNames);
        Trim(connection, transaction, settings, now);
        transaction.Commit();
    }

    private void InsertEvents(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<SecurityEvent> events,
        bool omitApplicationNames)
    {
        if (events.Count == 0) return;
        using var lastId = Command(connection, "SELECT last_id FROM event_statistics WHERE id=1");
        lastId.Transaction = transaction;
        long id = Convert.ToInt64(lastId.ExecuteScalar());
        using var insert = Command(connection, """
            INSERT INTO events(id,observed,source,application,title,severity,evidence)
            VALUES ($id,$time,$source,$application,$title,$severity,$evidence)
            """);
        insert.Transaction = transaction;
        foreach (var name in new[] { "$id", "$time", "$source", "$application", "$title", "$severity", "$evidence" })
            insert.Parameters.AddWithValue(name, DBNull.Value);
        insert.Prepare();
        foreach (var entry in events)
        {
            insert.Parameters["$id"].Value = checked(++id);
            insert.Parameters["$time"].Value = entry.ObservedUtc.ToUnixTimeMilliseconds();
            insert.Parameters["$source"].Value = entry.Source;
            insert.Parameters["$application"].Value = omitApplicationNames ? "" : entry.Application;
            insert.Parameters["$title"].Value = entry.Title;
            insert.Parameters["$severity"].Value = (int)entry.Severity;
            insert.Parameters["$evidence"].Value = evidenceProtection is null ? entry.Evidence : evidenceProtection.Protect(entry.Evidence);
            insert.ExecuteNonQuery();
        }
    }

    private static void Trim(SqliteConnection connection, SqliteTransaction transaction, GuardianSettings settings, DateTimeOffset now)
    {
        using var trim = Command(connection, """
            DELETE FROM events WHERE observed < $cutoff;
            DELETE FROM events WHERE id IN (SELECT id FROM events ORDER BY observed DESC,id DESC LIMIT -1 OFFSET $limit);
            """, ("$cutoff", now.AddDays(-settings.RetentionDays).ToUnixTimeMilliseconds()), ("$limit", settings.EventLimit));
        trim.Transaction = transaction;
        trim.ExecuteNonQuery();

        long limit = settings.HistoryMiB * 1048576L;
        using var total = Command(connection, "SELECT bytes FROM event_statistics WHERE id=1");
        total.Transaction = transaction;
        if (Convert.ToInt64(total.ExecuteScalar()) <= limit) return;

        using var quota = Command(connection, $"""
            DELETE FROM events WHERE id IN (
                SELECT id FROM (
                    SELECT id,SUM({EventBytes}) OVER (ORDER BY observed DESC,id DESC ROWS UNBOUNDED PRECEDING) AS total
                    FROM events
                ) WHERE total > $bytes
            )
            """, ("$bytes", limit));
        quota.Transaction = transaction;
        quota.ExecuteNonQuery();
    }

    public IReadOnlyList<SecurityEvent> Query(TimelineQuery query)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(query.Offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.Limit, 50_000);
        using var connection = Open();
        string text = query.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
        using var command = Command(connection, """
            SELECT observed,source,application,title,severity,CASE WHEN $include THEN evidence ELSE '' END,id,reviewed FROM events
            WHERE ($from IS NULL OR observed >= $from) AND ($to IS NULL OR observed <= $to)
              AND ($severity IS NULL OR severity=$severity)
              AND ($app IS NULL OR application=$app COLLATE NOCASE)
              AND (application LIKE $search ESCAPE '\' OR title LIKE $search ESCAPE '\')
            ORDER BY observed DESC,id DESC LIMIT $limit OFFSET $offset
            """, ("$from", query.FromUtc?.ToUnixTimeMilliseconds()), ("$to", query.ToUtc?.ToUnixTimeMilliseconds()),
            ("$severity", (int?)query.Severity), ("$search", $"%{text}%"), ("$limit", query.Limit), ("$offset", query.Offset),
            ("$app", query.ExactApplication), ("$include", query.IncludeEvidence));
        using var reader = command.ExecuteReader();
        var events = new List<SecurityEvent>();
        while (reader.Read())
            events.Add(new(DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(0)), reader.GetString(1),
                reader.GetString(2), reader.GetString(3), (Severity)reader.GetInt32(4), ReadEvidence(reader.GetValue(5)),
                reader.GetInt64(6), reader.GetBoolean(7)));
        return events;
    }

    private string ReadEvidence(object value)
    {
        if (value is string previous) return previous;
        if (value is byte[] encrypted && evidenceProtection is not null)
        {
            try { return evidenceProtection.Unprotect(encrypted); }
            catch (CryptographicException)
            {
                return "Evidencia protegida: el usuario actual no pudo descifrarla.";
            }
        }
        return "Evidencia protegida por el perfil de Windows.";
    }

    public int CountUnreviewed()
    {
        using var connection = Open();
        using var command = Command(connection, "SELECT COUNT(*) FROM events WHERE severity >= $review AND reviewed=0",
            ("$review", (int)Severity.Review));
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public void MarkReviewed(long id)
    {
        using var connection = Open();
        using var command = Command(connection, "UPDATE events SET reviewed=1 WHERE id=$id", ("$id", id));
        command.ExecuteNonQuery();
    }

    public void ClearHistory()
    {
        using var connection = Open();
        using var command = Command(connection, "DELETE FROM events; PRAGMA wal_checkpoint(TRUNCATE);");
        command.ExecuteNonQuery();
    }

    public int ClearBefore(DateTimeOffset cutoff)
    {
        using var connection = Open();
        using var command = Command(connection, "DELETE FROM events WHERE observed < $cutoff",
            ("$cutoff", cutoff.ToUnixTimeMilliseconds()));
        int erased = command.ExecuteNonQuery();
        using var checkpoint = Command(connection, "PRAGMA wal_checkpoint(TRUNCATE)");
        checkpoint.ExecuteNonQuery();
        return erased;
    }

    public IReadOnlyList<string> GetAuditFolders()
    {
        using var connection = Open();
        using var command = Command(connection, "SELECT path FROM audit_scope ORDER BY path");
        using var reader = command.ExecuteReader();
        var paths = new List<string>();
        while (reader.Read()) paths.Add(reader.GetString(0));
        return paths;
    }

    public void SetFolderAudit(string path, bool enabled)
    {
        using var connection = Open();
        using var command = Command(connection, enabled
            ? "INSERT OR IGNORE INTO audit_scope(path) SELECT path FROM folders WHERE path=$path"
            : "DELETE FROM audit_scope WHERE path=$path", ("$path", path));
        command.ExecuteNonQuery();
    }

    public void SetIntegrityBaseline(string path, string digest)
    {
        using var connection = Open();
        using var command = Command(connection, """
            INSERT INTO integrity(path,digest) SELECT path,$digest FROM watched WHERE path=$path
            ON CONFLICT(path) DO UPDATE SET digest=excluded.digest,notified=NULL
            """, ("$path", path), ("$digest", digest));
        if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("La aplicación ya no está en vigilancia.");
    }

    public IReadOnlyList<IntegrityBaseline> GetIntegrityBaselines()
    {
        using var connection = Open();
        using var command = Command(connection, "SELECT path,digest,notified FROM integrity ORDER BY path");
        using var reader = command.ExecuteReader();
        var items = new List<IntegrityBaseline>();
        while (reader.Read()) items.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        return items;
    }

    public void RemoveIntegrityBaseline(string path)
    {
        using var connection = Open();
        using var command = Command(connection, "DELETE FROM integrity WHERE path=$path", ("$path", path));
        command.ExecuteNonQuery();
    }

    public bool RecordIntegrityChange(IntegrityBaseline baseline, string digest, SecurityEvent entry)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var update = Command(connection, """
            UPDATE integrity SET notified=$new WHERE path=$path AND digest=$baseline
            AND (notified IS NULL OR notified <> $new)
            """, ("$new", digest), ("$path", baseline.Path), ("$baseline", baseline.Digest));
        update.Transaction = transaction;
        if (update.ExecuteNonQuery() == 0) return false;
        var settings = LoadSettings(connection, transaction);
        InsertEvents(connection, transaction, [entry], settings.OmitApplicationNames);
        Trim(connection, transaction, settings, entry.ObservedUtc);
        transaction.Commit();
        return true;
    }

    public IReadOnlyList<WatchedApplication> GetWatched()
    {
        using var connection = Open();
        using var command = Command(connection, "SELECT path,threshold,peak FROM watched ORDER BY path");
        using var reader = command.ExecuteReader();
        var result = new List<WatchedApplication>();
        while (reader.Read()) result.Add(new(reader.GetString(0), reader.GetDouble(1), reader.GetInt64(2)));
        return result;
    }

    public void Watch(string path, double threshold)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Selecciona una ruta absoluta.", nameof(path));
        if (!double.IsFinite(threshold) || threshold is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(threshold));
        using var connection = Open();
        using var command = Command(connection, """
            INSERT INTO watched SELECT $path,$threshold,0 WHERE (SELECT COUNT(*) FROM watched) < 100
              OR EXISTS (SELECT 1 FROM watched WHERE path=$path)
            ON CONFLICT(path) DO UPDATE SET threshold=$threshold
            """, ("$path", path), ("$threshold", threshold));
        if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("Se alcanzó el límite de 100 aplicaciones.");
    }

    public void RemoveWatched(string path)
    {
        using var connection = Open();
        using var command = Command(connection, "DELETE FROM watched WHERE path=$path", ("$path", path));
        command.ExecuteNonQuery();
    }

    public void UpdatePeak(string path, long peak) => UpdatePeaks([(path, peak)]);

    public void UpdatePeaks(IReadOnlyList<(string Path, long Peak)> peaks)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = Command(connection, "UPDATE watched SET peak=$peak WHERE path=$path AND peak<$peak",
            ("$path", ""), ("$peak", 0L));
        command.Transaction = transaction;
        command.Prepare();
        foreach (var (path, peak) in peaks)
        {
            command.Parameters["$path"].Value = path;
            command.Parameters["$peak"].Value = peak;
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public IReadOnlyList<string> GetFolders()
    {
        using var connection = Open();
        using var command = Command(connection, "SELECT path FROM folders ORDER BY path");
        using var reader = command.ExecuteReader();
        var paths = new List<string>();
        while (reader.Read()) paths.Add(reader.GetString(0));
        return paths;
    }

    public void AddFolder(string path)
    {
        using var connection = Open();
        using var command = Command(connection, "INSERT OR IGNORE INTO folders SELECT $path WHERE (SELECT COUNT(*) FROM folders) < 8",
            ("$path", path));
        command.ExecuteNonQuery();
    }

    public void RemoveFolder(string path)
    {
        using var connection = Open();
        using var command = Command(connection, "DELETE FROM folders WHERE path=$path", ("$path", path));
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        try
        {
            connection.Open();
            using var pragma = Command(connection, "PRAGMA secure_delete = ON; PRAGMA foreign_keys = ON; PRAGMA journal_size_limit = 1048576;");
            pragma.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }
}
