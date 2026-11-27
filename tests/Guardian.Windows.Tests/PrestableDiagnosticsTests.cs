using Guardian.Core;
using Guardian.Infrastructure;
using Guardian.Network;
using Guardian.Processes;
using Guardian.Windows;

namespace Guardian.Windows.Tests;

[Collection("Guardian ETW")]
public sealed class PrestableDiagnosticsTests
{
    [Fact]
    public async Task SyntheticSuiteSeesFileLoopbackProcessAndDatabaseSignals()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var suite = new SyntheticDiagnostics(new ProcessSensor(), new NetworkSensor());
        var results = await suite.RunAsync(timeout.Token);
        Assert.Equal(4, results.Count);
        Assert.All(results, result => Assert.True(result.Passed, $"{result.Test}: {result.Result}"));
    }

    [EtwFixtureFact]
    public void RecoveryLeavesSessionsWithADifferentNativeIdentityAlone()
    {
        var folder = Directory.CreateTempSubdirectory("guardian-etw-test-");
        try
        {
            var recovery = new EtwRecovery(folder.FullName, 608);
            var expected = Guid.NewGuid();
            string name = $"GuardianPCPro-{expected:N}";
            Guid different = Guid.NewGuid();
            using var unrelated = new OwnedKernelSession(name, different);
            recovery.Write(new(name, expected, int.MaxValue, DateTime.UtcNow.AddDays(-1).Ticks));

            Assert.Equal(DiagnosticState.Error, recovery.Recover().State);
            Assert.True(OwnedKernelSession.IsPresent(name, different));
            Assert.Single(folder.EnumerateFiles());
        }
        finally { folder.Delete(recursive: true); }
    }

    [EtwFixtureFact]
    public void RecoveryRemovesOnlyTheVerifiedOrphanedSession()
    {
        var folder = Directory.CreateTempSubdirectory("guardian-etw-test-");
        try
        {
            var recovery = new EtwRecovery(folder.FullName, 609);
            Guid identity = Guid.NewGuid();
            string name = $"GuardianPCPro-{identity:N}";
            using var trace = new OwnedKernelSession(name, identity);
            recovery.Write(new(name, identity, int.MaxValue, DateTime.UtcNow.AddDays(-1).Ticks));

            Assert.Equal(DiagnosticState.Available, recovery.Recover().State);
            Assert.False(OwnedKernelSession.IsPresent(name, identity));
            Assert.Empty(folder.EnumerateFiles());
        }
        finally { folder.Delete(recursive: true); }
    }
}
