using Guardian.Core;
using Guardian.Storage;
using Microsoft.Data.Sqlite;

namespace Guardian.Integration.Tests;

public sealed class DatabaseMaintenanceTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("guardian-db-check-");

    [Fact]
    public void InspectNeverCreatesAMissingDatabaseOrChangesTheSchema()
    {
        var path = Path.Combine(folder.FullName, "guardian.db");
        var store = new LocalStore(path);
        Assert.Equal(DiagnosticState.Unavailable, store.Inspect(CancellationToken.None).Health.State);
        Assert.False(File.Exists(path));

        store.Initialize();
        var status = store.Inspect(CancellationToken.None);
        Assert.Equal(LocalStore.CurrentSchema, status.Schema);
        Assert.Equal(DiagnosticState.Available, status.Health.State);
        Assert.True(status.PhysicalBytes > 0);
    }

    [Fact]
    public void BackupIsAConsistentSnapshotAndNeverOverwritesAnExistingCopy()
    {
        var store = new LocalStore(Path.Combine(folder.FullName, "guardian.db"));
        store.Initialize();
        store.SaveSettings(new GuardianSettings(EnableEtw: true, SetupCompleted: true));
        string executable = Path.Combine(folder.FullName, "sample.exe");
        store.Watch(executable, 47);
        var time = DateTimeOffset.UtcNow;
        store.Record([new(time, "Sintético", "Sample", "Muestra", Severity.Review, "Contenido sintético")], time);

        var path = Path.Combine(folder.FullName, "sample.guardian-backup");
        store.BackupTo(path, CancellationToken.None);
        var backup = new LocalStore(path);
        Assert.Equal(DiagnosticState.Available, backup.Inspect(CancellationToken.None).Health.State);
        Assert.True(backup.LoadSettings().EnableEtw);
        Assert.Equal(47, Assert.Single(backup.GetWatched()).CpuThreshold);
        Assert.Equal("Muestra", Assert.Single(backup.Query(new TimelineQuery())).Title);
        Assert.Throws<IOException>(() => store.BackupTo(path, CancellationToken.None));
        Assert.Empty(folder.EnumerateFiles("*.tmp"));
    }

    [Fact]
    public void InitializationRejectsAFutureSchemaWithoutRewritingIt()
    {
        string path = Path.Combine(folder.FullName, "guardian.db");
        int version = LocalStore.CurrentSchema + 1;
        using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA user_version = {version};";
            command.ExecuteNonQuery();
        }

        var store = new LocalStore(path);
        Assert.Throws<InvalidDataException>(store.Initialize);
        Assert.Equal(version, store.Inspect(CancellationToken.None).Schema);
    }

    public void Dispose() => folder.Delete(recursive: true);
}
