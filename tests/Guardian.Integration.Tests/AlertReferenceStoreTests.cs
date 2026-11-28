using System.Text;
using Guardian.Core;
using Guardian.Storage;
using Microsoft.Data.Sqlite;

namespace Guardian.Integration.Tests;

public sealed class AlertReferenceStoreTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("guardian-reference-tests-");

    [Fact]
    public void MigratesPriorSchemaAndKeepsProtectedPreferencesScopedToWatchedApplication()
    {
        string database = Path.Combine(folder.FullName, "guardian.db");
        string executable = Path.Combine(folder.FullName, "sample.exe");
        string excluded = Path.Combine(folder.FullName, "cache");
        var previous = new LocalStore(database);
        previous.Initialize();
        previous.Watch(executable, 50);

        using var connection = new SqliteConnection($"Data Source={database};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DROP TABLE connection_references; DROP TABLE private_preferences; PRAGMA user_version=5;";
        command.ExecuteNonQuery();

        var current = new LocalStore(database, new TestProtection());
        current.Initialize();
        Assert.Equal(6, current.Inspect(CancellationToken.None).Schema);
        Assert.Equal(executable, Assert.Single(current.GetWatched()).Executable);
        current.SetConnectionReference(executable, ["192.0.2.3:443"]);
        current.SaveBurstExclusions(new([excluded], [".tmp"]));

        Assert.Equal("192.0.2.3:443", Assert.Single(Assert.Single(current.GetConnectionReferences()).Endpoints));
        Assert.Equal(excluded, Assert.Single(current.GetBurstExclusions().Directories));
        foreach (string table in new[] { "connection_references", "private_preferences" })
        {
            command.CommandText = $"SELECT typeof(payload) FROM {table}";
            Assert.Equal("blob", command.ExecuteScalar());
        }
        Assert.Empty(previous.GetConnectionReferences());
        Assert.Empty(previous.GetBurstExclusions().Directories);

        current.RemoveWatched(executable);
        Assert.Empty(current.GetConnectionReferences());
        Assert.Equal(".tmp", Assert.Single(current.GetBurstExclusions().Extensions));
        Assert.Throws<InvalidOperationException>(() => current.SetConnectionReference(executable, ["192.0.2.3:443"]));
    }

    private sealed class TestProtection : IEventEvidenceProtection
    {
        public byte[] Protect(string evidence) => Encoding.UTF8.GetBytes(evidence).Reverse().ToArray();
        public string Unprotect(byte[] payload) => Encoding.UTF8.GetString(payload.Reverse().ToArray());
    }

    public void Dispose() => folder.Delete(recursive: true);
}
