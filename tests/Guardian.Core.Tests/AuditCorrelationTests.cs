using Guardian.Core;

namespace Guardian.Core.Tests;

public sealed class AuditCorrelationTests
{
    private static readonly DateTimeOffset Time = DateTimeOffset.UnixEpoch.AddHours(1);
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "guardian-audit");

    [Fact]
    public void ReadDataPreservesEventProcessEvidenceAndRelativePath()
    {
        var item = FileReadObservation.FromAudit(Time, Fields(Path.Combine(Folder, "notes.txt"), "0x81"), [Folder]);
        Assert.NotNull(item);
        Assert.Equal("notes.txt", item.RelativePath);
        Assert.Equal(114, item.Pid);
        Assert.Equal("sample.exe", item.ImagePath);
    }

    [Theory]
    [InlineData("0x80")]
    [InlineData("0x2")]
    [InlineData("unknown")]
    public void AttributesAndWritesDoNotCountAsReadData(string mask)
    {
        Assert.Null(FileReadObservation.FromAudit(Time, Fields(Path.Combine(Folder, "notes.txt"), mask), [Folder]));
    }

    [Fact]
    public void SiblingAndTraversedPathsAreOutsideTheScope()
    {
        Assert.Null(FileReadObservation.FromAudit(Time, Fields(Path.Combine(Folder + "-sibling", "notes.txt"), "0x1"), [Folder]));
        Assert.Null(FileReadObservation.FromAudit(Time, Fields(Path.Combine(Folder, "..", "notes.txt"), "0x1"), [Folder]));
    }

    [Fact]
    public void AssociatesOnlyAnOlderMatchingProcessAndConnectionsWithTheSameStartTime()
    {
        var entry = new FileReadObservation(Time, "notes.txt", 114, "sample.exe");
        var process = new ProcessObservation(114, "sample", Time.AddSeconds(-5), "sample.exe", 1, 1000);
        ConnectionObservation[] connections =
        [
            new(114, "TCPv4", "local", "203.0.113.4:443", null, OwnerStartedUtc: process.StartedUtc),
            new(114, "TCPv4", "local", "203.0.113.6:443", null, OwnerStartedUtc: Time.AddSeconds(1))
        ];
        var match = ObservationCorrelation.Match(entry, Time.AddSeconds(10), [process], connections);
        Assert.Equal("sample", match.Application);
        Assert.Equal("203.0.113.4:443", match.ConcurrentEndpoints);
        Assert.Equal(entry, ObservationCorrelation.Match(entry, Time.AddSeconds(10),
            [process with { StartedUtc = Time.AddSeconds(1) }], connections));
        Assert.Equal(entry, ObservationCorrelation.Match(entry, Time.AddSeconds(31), [process], connections));
    }

    [Fact]
    public void HistoryKeepsNoFullFilePathEvenWhenNamesAreEnabled()
    {
        var change = new SecurityEvent(Time, "Synthetic", "", "Creación", Severity.Information, Path.Combine(Folder, "private.txt"));
        Assert.DoesNotContain("private.txt", FileHistoryPrivacy.Minimize(change, false).Evidence);
        Assert.Equal("private.txt", FileHistoryPrivacy.Minimize(change, true).Evidence);
    }

    private static Dictionary<string, string> Fields(string path, string mask) => new()
    {
        ["ObjectType"] = "File", ["ObjectName"] = path, ["AccessMask"] = mask,
        ["ProcessId"] = "0x72", ["ProcessName"] = "sample.exe"
    };
}
