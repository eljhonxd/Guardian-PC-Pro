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

    private static OptimizerSample Sample(DateTimeOffset time) =>
        new(time, 20, 100, 60, 30, 100, 100, null, null, null, null, null, null, null, null, null, null, null, TimeSpan.Zero);
}
