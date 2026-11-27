using Guardian.Core;
using Guardian.Infrastructure;
using Guardian.Storage;
using Guardian.ThreatDetection;

namespace Guardian.Core.Tests;

public sealed class MonitoringSessionTests
{
    [Fact]
    public void CoverageFailureRemainsExplicitDespiteOtherSensorsBeingAvailable()
    {
        var folder = Directory.CreateTempSubdirectory("guardian-session-");
        try
        {
            var store = new LocalStore(Path.Combine(folder.FullName, "monitor.db"));
            store.Initialize();
            var monitor = new MonitoringSession(new Processes(), new Network(), new Resources(), store, new());
            var result = monitor.Collect(new(), CancellationToken.None);
            Assert.Equal(SensorState.Unavailable, result.Network.State);
            Assert.Empty(result.Network.Data);
            Assert.Single(result.Processes.Data);
            Assert.Null(result.Resources.Data.CpuPercent);
            Assert.Empty(result.NewAlerts);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void CancelledCollectionDoesNotRequireStorageOrNativeSensors()
    {
        var store = new LocalStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "unused.db"));
        var monitor = new MonitoringSession(new Processes(), new Network(), new Resources(), store, new SustainedCpuRule());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => monitor.Collect(new(), cancellation.Token));
    }

    private sealed class Processes : IProcessSensor
    {
        public SensorResult<IReadOnlyList<ProcessObservation>> Read(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return new([new(17, "Synthetic", null, null, null, null)], SensorState.Partial, "Sintético");
        }

        public void Reset() { }
    }

    private sealed class Network : INetworkSensor
    {
        public SensorResult<IReadOnlyList<ConnectionObservation>> Read(CancellationToken token) =>
            new([], SensorState.Unavailable, "Sintético", "Permisos insuficientes");
    }

    private sealed class Resources : IResourceSensor
    {
        public SensorResult<ResourceObservation> Read(CancellationToken token) =>
            new(new(null, null, null), SensorState.Partial, "Sintético");

        public void Reset() { }
    }
}
