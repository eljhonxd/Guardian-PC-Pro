using System.IO;
using System.Security.Cryptography;
using Guardian.Core;
using Guardian.Windows;

namespace Guardian.Windows.Tests;

public sealed class OptimizerWindowsTests
{
    [Fact]
    public async Task SafeCleanupVerifiesIdentityRecoversAndPurgesOnlyTheSelectedTemporary()
    {
        var profile = Directory.CreateTempSubdirectory("optimizer-fixture-");
        try
        {
            string directory = profile.FullName;
            var service = new OptimizerFiles(directory);
            string old = Path.Combine(directory, $".guardian-{Guid.NewGuid():N}.tmp");
            string recent = Path.Combine(directory, $".guardian-{Guid.NewGuid():N}.tmp");
            string excluded = Path.Combine(directory, "proyecto.safetensors");
            foreach (string file in new[] { old, recent, excluded }) File.WriteAllText(file, "benign synthetic test");
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3));
            File.SetLastWriteTimeUtc(excluded, DateTime.UtcNow.AddDays(-3));
            var candidate = Assert.Single(service.Inspect(CancellationToken.None));
            Assert.Equal(old, candidate.Path);
            var plan = service.Plan(candidate);
            using (File.Open(old, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
                Assert.Throws<IOException>(() => service.Move(plan));
            service.Move(plan);
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(plan.RecoveryPath));
            File.WriteAllText(old, "replacement must not be overwritten");
            Assert.Throws<IOException>(() => service.Move(plan, restoring: true));
            Assert.Equal("replacement must not be overwritten", File.ReadAllText(old));
            File.Delete(old);
            service.Move(plan, restoring: true);
            Assert.True(File.Exists(old));
            Assert.False(File.Exists(plan.RecoveryPath));

            var journal = new OptimizerJournal(Path.Combine(directory, "test-journal"));
            var record = new OptimizationRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, "synthetic", "test",
                old, "", "", File: plan);
            await journal.SaveAsync(record, CancellationToken.None);
            Assert.Equal(record, Assert.Single((await journal.ReadAsync(CancellationToken.None)).Records));
            Assert.DoesNotContain(old, File.ReadAllText(Directory.GetFiles(Path.Combine(directory, "test-journal")).Single()));

            var item = new StorageItem(old, candidate.Bytes, candidate.ModifiedUtc);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(old))),
                await OptimizerFiles.HashAsync(item, CancellationToken.None));
            service.Move(plan);
            Assert.Equal(candidate.Bytes, service.Purge(plan));
            Assert.False(File.Exists(plan.RecoveryPath));
            Assert.True(File.Exists(excluded));
            Assert.True(File.Exists(recent));
        }
        finally { profile.Delete(recursive: true); }
    }

    [Fact]
    public async Task NativeSensorsReportRealMemoryAndElapsedUptime()
    {
        using var sensors = new OptimizerSensors();
        var initial = sensors.Read(CancellationToken.None);
        await Task.Delay(1200);
        var next = sensors.Read(CancellationToken.None);
        Assert.True(next.Sample.RamTotal is > 0);
        Assert.True(next.Sample.RamAvailable <= next.Sample.RamTotal);
        Assert.True(next.Sample.CommitLimit >= next.Sample.Committed);
        Assert.True(next.Sample.Uptime > initial.Sample.Uptime);
        Assert.InRange(Assert.IsType<double>(next.Sample.Cpu), 0, 100);
    }
}
