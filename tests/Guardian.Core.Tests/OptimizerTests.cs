using System.Security.Cryptography;
using Guardian.Core;

namespace Guardian.Core.Tests;

public sealed class OptimizerTests
{
    [Fact]
    public void DiagnosisNeedsRecentSustainedEvidenceAndDoesNotTreatCacheAsPressure()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var a = Sample(now);
        var b = Sample(now.AddSeconds(3));
        var c = Sample(now.AddSeconds(6));
        Assert.Empty(OptimizationDiagnosis.Analyze([a, b, c], []));
        Assert.Empty(OptimizationDiagnosis.Analyze([a with { Cpu = 95 }, b, c with { Cpu = 95 }], []));
        Assert.Empty(OptimizationDiagnosis.Analyze([a with { Cpu = 95 }, b with { Cpu = 95 },
            c with { Cpu = 95, Time = now.AddMinutes(5) }], []));
        var busy = new[] { a, b, c }.Select(x => x with
        {
            Cpu = 97, RamAvailable = 5, Committed = 95, PageReads = 60, DiskActive = 97, DiskLatencyMs = 35
        }).ToArray();
        Assert.Equal(5, OptimizationDiagnosis.Analyze(busy, [new("C:", "Fija", 1_000, 10)]).Count);
    }

    [Fact]
    public async Task DuplicateCheckIsOptInSkipsLinksAndConfirmsEqualSizedFilesByHash()
    {
        var root = Directory.CreateTempSubdirectory("guardian-optimizer-test-");
        var other = Directory.CreateTempSubdirectory("guardian-optimizer-excluded-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "a.txt"), "abc");
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "b.txt"), "abc");
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "c.txt"), "def");
            await File.WriteAllTextAsync(Path.Combine(other.FullName, "outside.txt"), "abc");
            if (!OperatingSystem.IsWindows())
                Directory.CreateSymbolicLink(Path.Combine(root.FullName, "outside"), other.FullName);
            var paths = new List<string>();
            async Task<string?> Hash(StorageItem item, CancellationToken token)
            {
                paths.Add(item.Path);
                using var stream = File.OpenRead(item.Path);
                return Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
            }

            var passive = await StorageExplorer.ScanAsync(root.FullName, false, Hash, CancellationToken.None);
            Assert.Empty(paths);
            Assert.Empty(passive.Duplicates);
            var active = await StorageExplorer.ScanAsync(root.FullName, true, Hash, CancellationToken.None);
            Assert.Equal(3, paths.Count);
            Assert.Equal(2, Assert.Single(active.Duplicates).Paths.Count);
            Assert.Equal(9, Assert.Single(active.Categories).Bytes);
            Assert.DoesNotContain(paths, p => p.Contains("outside", StringComparison.Ordinal));
            var limited = await StorageExplorer.ScanAsync(root.FullName, true, Hash, CancellationToken.None,
                hashByteLimit: 2);
            Assert.True(limited.Limited);
            Assert.Empty(limited.Duplicates);
            using var cancel = new CancellationTokenSource();
            Task<string?> CancelHash(StorageItem item, CancellationToken token)
            {
                cancel.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.FromResult<string?>(null);
            }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                StorageExplorer.ScanAsync(root.FullName, true, CancelHash, cancel.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                StorageExplorer.ScanAsync(root.FullName, true, Hash, new CancellationToken(true)));
        }
        finally
        {
            root.Delete(recursive: true);
            other.Delete(recursive: true);
        }
    }

    [Fact]
    public void DiagnosisDistinguishesSlowDiskBusyGpuAndMatchedVideoMemory()
    {
        var start = DateTimeOffset.UtcNow;
        var samples = Enumerable.Range(0, 3).Select(i => Sample(start.AddSeconds(i * 3)) with
        {
            RamAvailable = 8, Committed = 92, PageReads = 58,
            Disks = [new("0 C:", 92, 2), new("1 D:", 10, 28)],
            Gpu = 96, MaximumVramFraction = 0.97
        }).ToArray();
        var findings = OptimizationDiagnosis.Analyze(samples, [],
            [new("Render de prueba", 200, 36, 512 * 1024 * 1024, 85, false)],
            [new("GPU sintética", "Fuente de prueba", 89, 87), new("Disco sintético", "Fuente de prueba", 40, 70)]);
        Assert.Contains(findings, f => f.Evidence.Contains("0 C:") && f.Evidence.Contains("actividad") && !f.Evidence.Contains("latencia"));
        Assert.Contains(findings, f => f.Evidence.Contains("1 D:") && f.Evidence.Contains("latencia") && !f.Evidence.Contains("actividad"));
        Assert.Contains(findings, f => f.Evidence.Contains("motor gráfico"));
        Assert.Contains(findings, f => f.Evidence.Contains("VRAM"));
        Assert.Contains(findings, f => f.Evidence.Contains("89 °C"));
        Assert.DoesNotContain(findings, f => f.Evidence.Contains("40 °C"));
        Assert.Contains(findings, f => f.Evidence.Contains("PID 200") && f.Evidence.Contains("ventana"));
        Assert.Contains(findings, f => f.Evidence.Contains("aumentó 85 MiB"));
        Assert.DoesNotContain(OptimizationDiagnosis.Analyze(samples.Select(s => s with
            { MaximumVramFraction = null, DedicatedGpuMemory = ulong.MaxValue }).ToArray(), []),
            f => f.Evidence.Contains("VRAM"));
    }

    [Fact]
    public void PrivateGrowthRequiresFrequentSamplesAndToleratesSmallReleases()
    {
        var history = new OptimizerProcessWindow(4);
        const int mib = 1024 * 1024;
        Assert.Null(history.Add(1, 0, 300 * mib).GrowthMiB);
        history.Add(7, 5, 330 * mib);
        history.Add(13, 11, 360 * mib);
        history.Add(19, 17, 355 * mib);
        var increase = history.Add(25, 23, 390 * mib);
        Assert.Equal(90d, increase.GrowthMiB);
        Assert.InRange(Assert.IsType<double>(increase.Sustained), 23, 25);
        Assert.Null(history.Add(31, 30, 330 * mib).GrowthMiB);
        Assert.Null(history.Add(85, 30, 600 * mib).GrowthMiB);
    }

    private static OptimizerSample Sample(DateTimeOffset time) =>
        new(time, 20, 100, 60, 30, 100, 100, null, null, null, null, null, null, null, null, null, null, null, TimeSpan.Zero);
}
