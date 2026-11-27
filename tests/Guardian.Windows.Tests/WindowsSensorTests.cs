using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Guardian.Core;
using Guardian.Network;
using Guardian.Processes;
using Guardian.RemoteAccess;
using Guardian.Windows;

namespace Guardian.Windows.Tests;

public sealed class WindowsSensorTests
{
    [Fact]
    public void CurrentProcessIsVisibleAndResourcesAreReal()
    {
        using var current = Process.GetCurrentProcess();
        var record = Assert.Single(new ProcessSensor().Read(CancellationToken.None).Data, item => item.Pid == current.Id);
        Assert.NotNull(record.StartedUtc);
        Assert.True(record.MemoryBytes > 0);
        var usage = new ResourceSensor().Read(CancellationToken.None).Data;
        Assert.InRange(Assert.IsType<double>(usage.MemoryPercent), 0, 100);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WindowsTableIdentifiesLocalListener(bool ipv6)
    {
        var listener = new TcpListener(ipv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var result = new NetworkSensor().Read(CancellationToken.None);
            Assert.Contains(result.Data, item => item.Pid == Environment.ProcessId &&
                item.LocalEndpoint == listener.LocalEndpoint.ToString() && item.Protocol == (ipv6 ? "TCPv6" : "TCPv4"));
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public void SensorsObserveCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => new ProcessSensor().Read(cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => new NetworkSensor().Read(cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => new ResourceSensor().Read(cancellation.Token));
    }

    [Fact]
    public async Task ShortLivedProcessDoesNotPreventSampling()
    {
        string interpreter = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        using var child = Process.Start(new ProcessStartInfo(interpreter, "/d /c exit 0") { CreateNoWindow = true, UseShellExecute = false });
        Assert.NotNull(child);
        var sensor = new ProcessSensor();
        _ = sensor.Read(CancellationToken.None);
        await child.WaitForExitAsync();
        Assert.Contains(sensor.Read(CancellationToken.None).Data, item => item.Pid == Environment.ProcessId);
    }

    [Fact]
    public void MissingSecurityLogAccessProducesAnExplicitSensorState()
    {
        var result = new WindowsEventSources().ReadRemote(CancellationToken.None);
        Assert.Equal("Security", result.Source);
        Assert.InRange(result.Data.Count, 0, 100);
        if (result.State != SensorState.Available) Assert.False(string.IsNullOrWhiteSpace(result.Detail));
    }
}
