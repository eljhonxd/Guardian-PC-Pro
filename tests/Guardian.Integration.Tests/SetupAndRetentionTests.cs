using Guardian.Core;
using Guardian.Storage;
using Microsoft.Data.Sqlite;

namespace Guardian.Integration.Tests;

public sealed class SetupAndRetentionTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("guardian-040-");

    [Fact]
    public void SetupPreservesExistingThresholdsAndRollsBackAnOverfullSelection()
    {
        var store = Create();
        string previousApp = Path.Combine(root.FullName, "previous.exe");
        string newApp = Path.Combine(root.FullName, "new.exe");
        store.Watch(previousApp, 82);
        var newFolders = Enumerable.Range(1, 9).Select(i => Path.Combine(root.FullName, $"folder-{i}")).ToArray();

        Assert.Throws<InvalidOperationException>(() => store.CompleteSetup(new(EnableEtw: true), [newApp], newFolders));
        Assert.Single(store.GetWatched());
        Assert.Empty(store.GetFolders());
        Assert.False(store.LoadSettings().SetupCompleted);

        store.CompleteSetup(new(EnableEtw: true), [newApp, previousApp], newFolders.Take(8).ToArray());
        Assert.Equal(82, store.GetWatched().Single(item => item.Executable == previousApp).CpuThreshold);
        Assert.Equal(8, store.GetFolders().Count);
        Assert.Empty(store.GetAuditFolders());
        Assert.True(store.LoadSettings().SetupCompleted);
        Assert.True(store.LoadSettings().EnableEtw);
    }

    [Fact]
    public void RowIdsAreNeverReusedAfterPurgesAndPreferencesPersistAcrossStarts()
    {
        var store = Create();
        var at = DateTimeOffset.UtcNow;
        var sample = new SecurityEvent(at, "Local", "Sample.exe", "Revisar", Severity.Review, "Sintético");
        store.Record([sample], at);
        var previousId = Assert.Single(store.Query(new TimelineQuery())).Id;
        store.MarkReviewed(previousId);
        store.ClearHistory();
        var restarted = Create();
        restarted.Record([sample], at);
        var row = Assert.Single(restarted.Query(new TimelineQuery(ExactApplication: "sample.exe", IncludeEvidence: false)));
        Assert.True(row.Id > previousId);
        Assert.Empty(row.Evidence);
        store.MarkReviewed(previousId);
        Assert.False(Assert.Single(restarted.Query(new TimelineQuery())).Reviewed);
    }

    [Fact]
    public void LegacyHistoryIsCountedInTheNewQuotaAndPreservesItsSequence()
    {
        var path = Path.Combine(root.FullName, "guardian.db");
        using (var legacy = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            legacy.Open();
            using var command = legacy.CreateCommand();
            command.CommandText = """
                CREATE TABLE events (id INTEGER PRIMARY KEY, observed INTEGER NOT NULL, source TEXT NOT NULL,
                    application TEXT NOT NULL, title TEXT NOT NULL, severity INTEGER NOT NULL,
                    evidence TEXT NOT NULL, reviewed INTEGER NOT NULL DEFAULT 0);
                INSERT INTO events(id,observed,source,application,title,severity,evidence)
                    VALUES(52,$time,'Sintético','Sample.exe','Anterior',2,$large);
                """;
            command.Parameters.AddWithValue("$time", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            command.Parameters.AddWithValue("$large", new string('x', 1_100_000));
            command.ExecuteNonQuery();
        }
        var migrated = Create();
        Assert.Equal(52L, Assert.Single(migrated.Query(new TimelineQuery())).Id);
        migrated.SaveSettings(new GuardianSettings(HistoryMiB: 1));
        Assert.Empty(migrated.Query(new TimelineQuery()));
        var at = DateTimeOffset.UtcNow;
        migrated.Record([new(at, "Sintético", "Sample.exe", "Nuevo", Severity.Information, "Texto")], at);
        Assert.Equal(53L, Assert.Single(migrated.Query(new TimelineQuery())).Id);
    }

    private LocalStore Create()
    {
        var store = new LocalStore(Path.Combine(root.FullName, "guardian.db"));
        store.Initialize();
        return store;
    }

    public void Dispose() => root.Delete(recursive: true);
}
