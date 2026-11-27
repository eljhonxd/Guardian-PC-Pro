using Guardian.Core;
using Guardian.Storage;

namespace Guardian.Integration.Tests;

public sealed class LocalStoreTests : IDisposable
{
    private readonly string path = Directory.CreateTempSubdirectory("guardian-db-").FullName;

    [Fact]
    public void StoreAppliesRetentionAndPageLimitOnWrite()
    {
        var store = Create();
        var now = DateTimeOffset.UtcNow;
        var settings = new GuardianSettings(RetentionDays: 7, EventLimit: 100);
        store.SaveSettings(settings);
        var synthetic = Enumerable.Range(0, 102).Select(i => Sample(now.AddSeconds(-i), $"App {i}")).ToList();
        synthetic.Add(Sample(now.AddDays(-8), "Expired"));
        store.Record(synthetic, now);

        Assert.Equal(100, store.Query(new TimelineQuery(Limit: 200)).Count);
        Assert.Empty(store.Query(new TimelineQuery(Search: "Expired")));
        var secondPage = store.Query(new TimelineQuery(Offset: 25, Limit: 25));
        Assert.Equal("App 25", secondPage[0].Application);
        Assert.Equal(settings, store.LoadSettings());
    }

    [Fact]
    public void SearchEscapesWildcardsAndSupportsDateAndSeverity()
    {
        var store = Create();
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        store.Record([Sample(now, "Example_%"), Sample(now.AddDays(-1), "ExampleXY"), Sample(now.AddDays(-1), "Older")],
            now);

        var match = Assert.Single(store.Query(new TimelineQuery("_%", Severity.Review, now)));
        Assert.Equal("Example_%", match.Application);
        Assert.Equal(3, store.CountUnreviewed());
        store.MarkReviewed(match.Id);
        Assert.Equal(2, store.CountUnreviewed());
        Assert.True(Assert.Single(store.Query(new TimelineQuery("_%"))).Reviewed);
        Assert.Empty(store.Query(new TimelineQuery(Severity: Severity.Confirmed)));
        store.ClearHistory();
        Assert.Empty(store.Query(new TimelineQuery()));
    }

    [Fact]
    public void SettingsAndWatchedPeakSurviveReopening()
    {
        var store = Create();
        string executable = Path.Combine(path, "synthetic.exe");
        store.Watch(executable, 45);
        store.UpdatePeak(executable, 5_000);
        store.UpdatePeak(executable, 4_000);
        store.Watch(executable, 60);

        var reopened = Create();
        Assert.Equal(new WatchedApplication(executable, 60, 5_000), Assert.Single(reopened.GetWatched()));
        reopened.RemoveWatched(executable);
        Assert.Empty(store.GetWatched());
    }

    [Fact]
    public void InvalidSettingsAreRejectedWithoutChangingTheDatabase()
    {
        var store = Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => store.SaveSettings(new GuardianSettings(EventLimit: 0)));
        Assert.Equal(new GuardianSettings(), store.LoadSettings());
    }

    [Fact]
    public void ProtectedEvidenceAndEarlierPlaintextCanShareTheSameDatabase()
    {
        var store = Create();
        var time = DateTimeOffset.UtcNow;
        store.Record([Sample(time, "Legacy")], time);
        var protectedStore = new LocalStore(Path.Combine(path, "guardian.db"), new TestProtection());
        protectedStore.Record([Sample(time.AddSeconds(1), "Protected")], time);

        var records = protectedStore.Query(new TimelineQuery());
        Assert.Equal(new[] { "Protected", "Legacy" }, records.Select(record => record.Application));
        Assert.All(records, record => Assert.Equal("Muestra de prueba.", record.Evidence));
        Assert.Contains("Evidencia protegida", store.Query(new TimelineQuery())[0].Evidence);
    }

    private sealed class TestProtection : IEventEvidenceProtection
    {
        public byte[] Protect(string evidence) => System.Text.Encoding.UTF8.GetBytes(evidence).Reverse().ToArray();
        public string Unprotect(byte[] protectedEvidence) => System.Text.Encoding.UTF8.GetString(protectedEvidence.Reverse().ToArray());
    }

    private LocalStore Create()
    {
        var store = new LocalStore(Path.Combine(path, "guardian.db"));
        store.Initialize();
        return store;
    }

    private static SecurityEvent Sample(DateTimeOffset time, string application) =>
        new(time, "Sintético", application, "Umbral superado", Severity.Review, "Muestra de prueba.");

    public void Dispose() => Directory.Delete(path, recursive: true);
}
