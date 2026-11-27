using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Guardian.Core;
using Guardian.ThreatDetection;
using Guardian.Windows;

namespace Guardian.Windows.Tests;

[Collection("Guardian ETW")]
public sealed class AdvancedWindowsTests
{
    [Fact]
    public void SelfSamplerMeasuresTheCurrentProcess()
    {
        var meter = new SelfPerformance();
        var first = meter.Read();
        Assert.Null(first.CpuPercent);
        Assert.True(first.WorkingSetBytes > 0);
        Assert.True(first.PrivateBytes > 0);
        Assert.InRange(meter.Read().CpuPercent!.Value, 0, 100);
    }

    [EtwFixtureFact]
    public async Task EtwCountsInnocuousTrafficInAnOwnedSession()
    {
        var kernel = new KernelActivity();
        using var process = Process.GetCurrentProcess();
        var identity = new ProcessIdentity(process.Id, process.StartTime.ToUniversalTime());
        var listener = new TcpListener(IPAddress.Loopback, 0);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        try
        {
            await kernel.SetEnabledAsync(true);
            while (kernel.Status.StartsWith("Iniciando", StringComparison.Ordinal))
                await Task.Delay(50, timeout.Token);
            Assert.Contains("ETW activo", kernel.Status);
            kernel.Advance(kernel.Take(), [identity], DateTimeOffset.UtcNow);
            listener.Start();
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
            using var server = await listener.AcceptTcpClientAsync(timeout.Token);
            using var sender = client.GetStream();
            using var receiver = server.GetStream();
            byte[] sent = "Guardian synthetic loopback"u8.ToArray();
            await sender.WriteAsync(sent, timeout.Token);
            var data = new byte[sent.Length];
            await receiver.ReadExactlyAsync(data, timeout.Token);
            Assert.Equal(sent, data);

            long total = 0;
            while (total == 0)
            {
                await Task.Delay(200, timeout.Token);
                total += kernel.Advance(kernel.Take(), [identity], DateTimeOffset.UtcNow).GetValueOrDefault(identity).Sent;
            }
            Assert.True(total >= sent.Length);
        }
        finally
        {
            listener.Stop();
            await kernel.SetEnabledAsync(false);
        }

        Assert.Equal("ETW desactivado.", kernel.Status);
    }

    [EtwFixtureFact]
    public async Task ConcurrentStopsAndRepeatedStartsLeaveNoGuardianEtwSessions()
    {
        static string[] Sessions() => Microsoft.Diagnostics.Tracing.Session.TraceEventSession.GetActiveSessionNames()
            .Where(name => name.StartsWith("GuardianPCPro-", StringComparison.Ordinal)).Order().ToArray();

        var before = Sessions();
        var kernel = new KernelActivity();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        for (int i = 0; i < 3; i++)
        {
            try
            {
                await kernel.SetEnabledAsync(true);
                while (kernel.Health.State == DiagnosticState.Unchecked)
                    await Task.Delay(50, timeout.Token);
                Assert.Equal(DiagnosticState.Active, kernel.Health.State);
            }
            finally
            {
                await Task.WhenAll(kernel.SetEnabledAsync(false), kernel.SetEnabledAsync(false));
            }
            Assert.Equal(DiagnosticState.Disabled, kernel.Health.State);
            Assert.Equal(before, Sessions());
        }
    }

    [YaraFixtureFact]
    public async Task YaraMatchesOnlyTheSyntheticFixture()
    {
        string engine = Environment.GetEnvironmentVariable("GUARDIAN_YARA_FIXTURE")!;
        string sha = Environment.GetEnvironmentVariable("GUARDIAN_YARA_SHA256")!;
        var directory = Directory.CreateTempSubdirectory("guardian-yara-native-");
        try
        {
            string rules = Path.Combine(directory.FullName, "sample.yar");
            string target = Path.Combine(directory.FullName, "sample.txt");
            await File.WriteAllTextAsync(rules, """
                rule guardian_synthetic {
                    strings:
                        $needle = "Guardian-local-fixture"
                    condition:
                        $needle
                }
                """);
            await File.WriteAllTextAsync(target, "Guardian-local-fixture");
            Assert.Contains("guardian_synthetic", await LocalYaraScanner.ScanAsync(engine, sha, rules, target, CancellationToken.None));
            await File.WriteAllTextAsync(target, "Texto inocuo diferente");
            Assert.Contains("no informó coincidencias", await LocalYaraScanner.ScanAsync(engine, sha, rules, target, CancellationToken.None));
        }
        finally { directory.Delete(recursive: true); }
    }
}

internal sealed class EtwFixtureFactAttribute : FactAttribute
{
    public EtwFixtureFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GUARDIAN_ETW_FIXTURE") != "1")
            Skip = "Requiere habilitar explícitamente la prueba ETW en un entorno autorizado.";
    }
}

internal sealed class YaraFixtureFactAttribute : FactAttribute
{
    public YaraFixtureFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GUARDIAN_YARA_FIXTURE")))
            Skip = "Requiere el motor oficial fijado por CI.";
    }
}
