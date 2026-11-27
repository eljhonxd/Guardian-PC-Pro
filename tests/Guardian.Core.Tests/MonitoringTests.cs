using Guardian.Core;
using Guardian.FileMonitor;
using Guardian.ThreatDetection;

namespace Guardian.Core.Tests;

public sealed class MonitoringTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
    private const string Path = "sample.exe";
    private static readonly WatchedApplication[] Watched = [new(Path, 30)];

    [Fact]
    public void SustainedUseProducesOneReviewWithEvidence()
    {
        var rule = new SustainedCpuRule();
        for (int seconds = 0; seconds < 30; seconds += 5)
            Assert.Empty(rule.Evaluate(Start.AddSeconds(seconds), 5, Watched, [Process(41)]));

        var alert = Assert.Single(rule.Evaluate(Start.AddSeconds(30), 5, Watched, [Process(41)]));
        Assert.Equal(Severity.Review, alert.Severity);
        Assert.Contains("30 s", alert.Evidence);
        Assert.Empty(rule.Evaluate(Start.AddSeconds(35), 5, Watched, [Process(41)]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(4d)]
    public void MissingOrLowSamplesBreakCorrelation(double? interruptedCpu)
    {
        var rule = new SustainedCpuRule();
        for (int seconds = 0; seconds < 30; seconds += 5)
            rule.Evaluate(Start.AddSeconds(seconds), 5, Watched, [Process(70)]);
        Assert.Empty(rule.Evaluate(Start.AddSeconds(30), 5, Watched, [Process(interruptedCpu)]));
        Assert.Empty(rule.Evaluate(Start.AddSeconds(35), 5, Watched, [Process(70)]));
    }

    [Fact]
    public void GapAndResetDoNotCountUnobservedTime()
    {
        var rule = new SustainedCpuRule();
        Assert.Empty(rule.Evaluate(Start, 5, Watched, [Process(70)]));
        Assert.Empty(rule.Evaluate(Start.AddMinutes(1), 5, Watched, [Process(70)]));
        rule.Reset();
        Assert.Empty(rule.Evaluate(Start.AddMinutes(2), 5, Watched, [Process(70)]));
    }

    [Fact]
    public void MissingFolderReportsUnavailableWithoutInventingEvents()
    {
        using var monitor = new FolderMonitor();
        string missing = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.Contains("Inaccesibles: 1", monitor.Configure([missing]));
        Assert.Empty(monitor.Drain());
    }

    private static ProcessObservation Process(double? cpu) => new(1, "sample", Start, Path, cpu, 1024);
}
