using Guardian.Core;
using Guardian.Storage;

namespace Guardian.Integration.Tests;

public sealed class AdvancedStoreTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("guardian-030-");

    [Fact]
    public void LogicalByteBudgetKeepsNewestEventsAndAllowsExplicitCutoff()
    {
        var store = Create();
        var time = DateTimeOffset.UtcNow;
        store.SaveSettings(new GuardianSettings(HistoryMiB: 1, OmitApplicationNames: true));
        var records = Enumerable.Range(0, 12).Select(i => new SecurityEvent(time.AddSeconds(i),
            "Synthetic", "Sensitive App", $"Sample {i}", Severity.Review, new string('b', 100_000))).ToArray();
        store.Record(records, time.AddSeconds(12));

        var remaining = store.Query(new TimelineQuery());
        Assert.Equal(10, remaining.Count);
        Assert.Equal("Sample 11", remaining[0].Title);
        Assert.All(remaining, item => Assert.Empty(item.Application));
        Assert.Equal(3, store.ClearBefore(time.AddSeconds(5)));
        Assert.Equal(7, store.Query(new TimelineQuery()).Count);
    }

    [Fact]
    public void RevokingAFolderAndRemovingItCannotLeaveLivePermission()
    {
        var store = Create();
        string folder = Path.Combine(root.FullName, "Synthetic");
        store.SetFolderAudit(folder, true);
        Assert.Empty(store.GetAuditFolders());
        store.AddFolder(folder);
        store.SetFolderAudit(folder, true);
        Assert.Equal(folder, Assert.Single(store.GetAuditFolders()));
        store.SetFolderAudit(folder, false);
        Assert.Empty(store.GetAuditFolders());
        store.SetFolderAudit(folder, true);
        store.RemoveFolder(folder);
        Assert.Empty(store.GetAuditFolders());
    }

    [Fact]
    public void IntegrityAlertIsPersistedOnceAndCannotOverwriteANewerBaseline()
    {
        var store = Create();
        string executable = Path.Combine(root.FullName, "synthetic.exe");
        store.Watch(executable, 35);
        store.SetIntegrityBaseline(executable, "old");
        var baseline = Assert.Single(store.GetIntegrityBaselines());
        var alert = new SecurityEvent(DateTimeOffset.UtcNow, "Synthetic", "Synthetic", "Integrity", Severity.Review, "sample");
        Assert.True(store.RecordIntegrityChange(baseline, "change", alert));
        Assert.False(store.RecordIntegrityChange(baseline, "change", alert));
        Assert.Single(store.Query(new TimelineQuery()));
        store.SetIntegrityBaseline(executable, "replacement");
        Assert.False(store.RecordIntegrityChange(baseline, "another", alert));
        store.RemoveWatched(executable);
        Assert.Empty(store.GetIntegrityBaselines());
    }

    private LocalStore Create()
    {
        var result = new LocalStore(Path.Combine(root.FullName, "guardian.db"));
        result.Initialize();
        return result;
    }

    public void Dispose() => root.Delete(recursive: true);
}
