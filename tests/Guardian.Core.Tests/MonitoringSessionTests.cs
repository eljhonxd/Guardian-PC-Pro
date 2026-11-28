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
    public void HighRamAndNonLoopbackConnectionStayObservableWithoutAnAlert()
    {
        var directory = Directory.CreateTempSubdirectory("guardian-review-only-");
        try
        {
            var store = new LocalStore(Path.Combine(directory.FullName, "guardian.db"));
            store.Initialize();
            var executable = Path.Combine(directory.FullName, "synthetic.exe");
            var started = DateTimeOffset.UtcNow.AddMinutes(-3);
            var process = new ProcessObservation(17, "Synthetic", started, executable, 2, 5L * 1024 * 1024 * 1024);
            var endpoint = new ConnectionObservation(17, "TCPv4", "192.0.2.2:19845", "198.51.100.2:443",
                "Establecida", OwnerStartedUtc: started);
            store.Watch(executable, 35);

            var monitor = new MonitoringSession(new Processes(process), new Network(endpoint), new Resources(), store, new());
            for (int i = 0; i < 2; i++)
            {
                var snapshot = monitor.Collect(new(), CancellationToken.None);
                var activity = Assert.Single(snapshot.Watched);
                Assert.Equal(5120d, activity.MemoryMiB);
                Assert.Equal(endpoint.RemoteEndpoint, activity.RemoteEndpoints);
                Assert.Empty(snapshot.NewAlerts);
            }
            Assert.Empty(store.Query(new TimelineQuery()));
        }
        finally { directory.Delete(recursive: true); }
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

    private sealed class Processes(ProcessObservation? sample = null) : IProcessSensor
    {
        public SensorResult<IReadOnlyList<ProcessObservation>> Read(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return sample is null
                ? new([new(17, "Synthetic", null, null, null, null)], SensorState.Partial, "Sintético")
                : new([sample], SensorState.Available, "Sintético");
        }

        public void Reset() { }
    }

    private sealed class Network(ConnectionObservation? sample = null) : INetworkSensor
    {
        public SensorResult<IReadOnlyList<ConnectionObservation>> Read(CancellationToken token) =>
            sample is null
                ? new([], SensorState.Unavailable, "Sintético", "Permisos insuficientes")
                : new([sample], SensorState.Available, "Sintético");
    }

    private sealed class Resources : IResourceSensor
    {
        public SensorResult<ResourceObservation> Read(CancellationToken token) =>
            new(new(null, null, null), SensorState.Partial, "Sintético");

        public void Reset() { }
    }
}
