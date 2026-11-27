using Guardian.Core;
using Microsoft.Data.Sqlite;

namespace Guardian.Storage;

public sealed record DatabaseInspection(SensorHealth Health, int? Schema, long? PhysicalBytes, long? ReusableBytes);

public sealed partial class LocalStore
{
    public DatabaseInspection Inspect(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var full = Path.GetFullPath(databasePath);
        if (!File.Exists(full))
            return new(new(DiagnosticState.Unavailable, "La base local todavía no existe o no es accesible."), null, null, null);
        try
        {
            LocalPathGuard.ValidateExisting(full);
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder(connectionString)
            {
                Mode = SqliteOpenMode.ReadOnly
            }.ToString());
            connection.Open();
            int version = ReadPragma(connection, "PRAGMA user_version");
            using var check = Command(connection, "PRAGMA quick_check(1)");
            bool consistent = string.Equals(check.ExecuteScalar() as string, "ok", StringComparison.Ordinal);
            long reusable = (long)ReadPragma(connection, "PRAGMA freelist_count") * ReadPragma(connection, "PRAGMA page_size");
            token.ThrowIfCancellationRequested();
            var health = !consistent
                ? new SensorHealth(DiagnosticState.Error, "SQLite encontró una inconsistencia. Conserva una copia de los datos.")
                : version > CurrentSchema
                    ? new SensorHealth(DiagnosticState.Partial, "Comprobación rápida correcta. El esquema pertenece a una versión posterior.")
                    : new SensorHealth(DiagnosticState.Available, "PRAGMA quick_check completado sin inconsistencias.");
            return new(health, version, FileSize(full) + FileSize(full + "-wal") + FileSize(full + "-shm"), reusable);
        }
        catch (Exception error) when (error is SqliteException or IOException or ArgumentException or UnauthorizedAccessException)
        {
            var state = error is UnauthorizedAccessException or SqliteException { SqliteErrorCode: 3 or 8 }
                ? DiagnosticState.PermissionDenied : DiagnosticState.Error;
            return new(new(state, "No se pudo comprobar SQLite con el acceso actual."), null, null, null);
        }
    }

    public void BackupTo(string destination, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(destination) ||
            !Path.GetExtension(destination).Equals(".guardian-backup", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Selecciona un archivo local nuevo con extensión .guardian-backup.");
        var directory = Path.GetDirectoryName(destination)!;
        LocalPathGuard.ValidateExisting(directory);
        var source = Path.GetFullPath(databasePath);
        LocalPathGuard.ValidateExisting(source);
        if (File.Exists(destination)) throw new IOException("El respaldo debe tener un nombre nuevo.");

        var temporary = Path.Combine(directory, $".guardian-backup-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            token.ThrowIfCancellationRequested();
            using (File.Open(temporary, FileMode.CreateNew)) created = true;
            using (var connection = Open())
            using (var command = Command(connection, "VACUUM INTO $output", ("$output", temporary)))
                command.ExecuteNonQuery();
            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }

    public void Compact(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        LocalPathGuard.ValidateExisting(Path.GetFullPath(databasePath));
        using var connection = Open();
        using var command = Command(connection, "PRAGMA wal_checkpoint(TRUNCATE); VACUUM; PRAGMA wal_checkpoint(TRUNCATE);");
        command.ExecuteNonQuery();
    }

    private static long FileSize(string path)
    {
        var info = new FileInfo(path);
        try { return info.Exists ? info.Length : 0; }
        catch (FileNotFoundException) { return 0; }
    }

    private static int ReadPragma(SqliteConnection connection, string pragma)
    {
        using var command = Command(connection, pragma);
        return Convert.ToInt32(command.ExecuteScalar());
    }
}
