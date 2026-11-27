using Guardian.Core;

namespace Guardian.Core.Tests;

public sealed class AdvancedActivityTests
{
    private static readonly DateTimeOffset Begin = DateTimeOffset.UnixEpoch.AddYears(50);

    [Fact]
    public void CapturedBytesNeverJoinAReusedPid()
    {
        var window = new ProcessActivityWindow();
        var old = new ProcessIdentity(8, Begin);
        window.Advance(window.Take(), [old], Begin);
        window.Observe(8, Begin.AddSeconds(1), ActivityKind.NetworkSend, 40);
        window.Observe(8, Begin.AddSeconds(2), ActivityKind.NetworkReceive, 60);
        var captured = window.Take();
        Assert.Empty(window.Advance(captured, [old with { StartedUtc = Begin.AddSeconds(3) }], Begin.AddSeconds(4)));
        var counts = window.Advance(captured, [old], Begin.AddSeconds(4));
        Assert.Equal(new ActivityBytes(Sent: 40, Received: 60), counts[old]);
    }

    [Fact]
    public void CaptureSwapsBuffersAndExcludesEventsOlderThanStart()
    {
        var window = new ProcessActivityWindow();
        var owner = new ProcessIdentity(22, Begin);
        window.Advance(window.Take(), [owner], Begin);
        window.Observe(22, Begin.AddSeconds(-1), ActivityKind.DiskWrite, 255);
        window.Observe(22, Begin.AddSeconds(1), ActivityKind.DiskRead, 64);
        var capture = window.Take();
        window.Observe(22, Begin.AddSeconds(3), ActivityKind.DiskWrite, 32);
        Assert.Equal(new ActivityBytes(DiskRead: 64), window.Advance(capture, [owner], Begin.AddSeconds(2))[owner]);
        Assert.Equal(new ActivityBytes(DiskWritten: 32), window.Advance(window.Take(), [owner], Begin.AddSeconds(4))[owner]);
    }

    [Fact]
    public void DurationResetsForRecycledIdentityAndUnobservedGaps()
    {
        var track = new ConnectionObservations();
        var sample = new ConnectionObservation(8, "TCPv4", "local", "remote", "Establecida", OwnerStartedUtc: Begin);
        Assert.Equal(TimeSpan.Zero, Assert.Single(track.Read(Begin, [sample], true)).ObservedDuration);
        Assert.Equal(TimeSpan.FromSeconds(4), Assert.Single(track.Read(Begin.AddSeconds(4), [sample], true)).ObservedDuration);
        var reused = sample with { OwnerStartedUtc = Begin.AddSeconds(5) };
        Assert.Equal(TimeSpan.Zero, Assert.Single(track.Read(Begin.AddSeconds(6), [reused], true)).ObservedDuration);
        Assert.Null(Assert.Single(track.Read(Begin.AddSeconds(7), [reused], false)).ObservedDuration);
        Assert.Equal(TimeSpan.Zero, Assert.Single(track.Read(Begin.AddSeconds(8), [reused], true)).ObservedDuration);
    }

    [Theory]
    [InlineData("0x2", "Escritura")]
    [InlineData("0x100", "Cambio de atributos")]
    [InlineData("0x10000", "Acceso de eliminación")]
    [InlineData("0x3", "Lectura/listado + Escritura")]
    public void LiveAuditDistinguishesRecordedAccessMasks(string mask, string expected)
    {
        string root = Path.Combine(Path.GetTempPath(), "Guardian");
        var fields = new Dictionary<string, string>
        {
            ["ObjectType"] = "File", ["ObjectName"] = Path.Combine(root, "synthetic.txt"), ["AccessMask"] = mask
        };
        Assert.Equal(expected, FileReadObservation.FromAudit(Begin, fields, [root], onlyRead: false)?.Operation);
    }

    [Fact]
    public void IntegrityNeedsTwoEqualDifferencesAndDoesNotRepeatAnAlreadyNotifiedDigest()
    {
        var changes = new IntegrityConfirmation();
        var baseline = new IntegrityBaseline("synthetic.exe", "previous");
        Assert.False(changes.Observe(baseline, "new"));
        Assert.False(changes.Observe(baseline, "different"));
        Assert.True(changes.Observe(baseline, "different"));
        Assert.False(changes.Observe(baseline with { Notified = "different" }, "different"));
    }
}
