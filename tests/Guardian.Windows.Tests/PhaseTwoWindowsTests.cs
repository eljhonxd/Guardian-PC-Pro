using Guardian.Core;
using Guardian.RemoteAccess;
using Guardian.Windows;

namespace Guardian.Windows.Tests;

public sealed class PhaseTwoWindowsTests
{
    [Fact]
    public void NewEvidenceRoundTripsThroughCurrentUserDpapi()
    {
        var protection = new WindowsEvidenceProtection();
        const string evidence = "evidencia sintética";
        byte[] encrypted = protection.Protect(evidence);
        Assert.NotEqual(System.Text.Encoding.UTF8.GetBytes(evidence), encrypted);
        Assert.Equal(evidence, protection.Unprotect(encrypted));
    }

    [Fact]
    public void AuditWithNoSelectedFoldersDoesNotReadSecurityLog()
    {
        var result = new FolderAudit().Read([], CancellationToken.None);
        Assert.Empty(result.Data);
        Assert.Equal(SensorState.Unavailable, result.State);
    }

    [Fact]
    public void RdpEnumerationObservesCancellationBeforeInvokingWindows()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => new RemoteSessions().Read(cancellation.Token));
    }
}
