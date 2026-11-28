using Guardian.Core;
using Guardian.ThreatDetection;

namespace Guardian.Core.Tests;

public sealed class FileChangeRuleTests
{
    [Fact]
    public void DistinctPathsAcrossSamplesProduceOneReview()
    {
        var rule = new FileChangeRule();
        string root = Path.Combine(Path.GetTempPath(), "guardian-synthetic");
        var time = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var first = Enumerable.Range(0, 7).Select(i => Change(time, Path.Combine(root, $"file-{i}"))).ToArray();
        var second = Enumerable.Range(4, 6).Select(i => Change(time.AddSeconds(5), Path.Combine(root, $"file-{i}"))).ToArray();

        Assert.Empty(rule.Evaluate(time, 10, [root], first.Concat(first).ToArray()));
        var alert = Assert.Single(rule.Evaluate(time.AddSeconds(5), 10, [root], second));
        Assert.Equal(Severity.Review, alert.Severity);
        Assert.Empty(rule.Evaluate(time.AddSeconds(10), 10, [root], second));
    }

    [Fact]
    public void UnrelatedAndExpiredPathsDoNotContribute()
    {
        var rule = new FileChangeRule();
        string root = Path.Combine(Path.GetTempPath(), "guardian-synthetic");
        var time = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var expired = Enumerable.Range(0, 10).Select(i => Change(time.AddSeconds(-61), Path.Combine(root, $"file-{i}")));
        var outside = Enumerable.Range(0, 10).Select(i => Change(time, Path.Combine(root + "-sibling", $"file-{i}")));
        Assert.Empty(rule.Evaluate(time, 10, [root], expired.Concat(outside).ToArray()));
    }

    [Fact]
    public void ExtensionRenamesAreCountedSeparatelyAndExclusionsAreBounded()
    {
        string root = Path.Combine(Path.GetTempPath(), "guardian-synthetic");
        string excluded = Path.Combine(root, "cache");
        string sibling = Path.Combine(root, "cache-sibling");
        var time = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var exclusions = new BurstExclusions([excluded], [".tmp"]);
        SecurityEvent[] Renames(string directory, string from) => Enumerable.Range(0, 5).Select(i =>
            new SecurityEvent(time, "Sintético", "", "Renombrado", Severity.Information,
                Path.Combine(directory, $"file-{i}.changed"), PreviousPath: Path.Combine(directory, $"file-{i}{from}"))).ToArray();

        var rule = new FileChangeRule();
        Assert.Empty(rule.Evaluate(time, 10, [root], Renames(excluded, ".txt"), exclusions));
        Assert.Empty(rule.Evaluate(time, 10, [root], Renames(sibling, ".tmp"), exclusions));
        var alert = Assert.Single(rule.Evaluate(time, 10, [root], Renames(sibling, ".txt"), exclusions));
        Assert.Equal(Severity.Review, alert.Severity);
        Assert.Contains("observados: 5", alert.Evidence);
        Assert.DoesNotContain(sibling, alert.Evidence);
    }

    private static SecurityEvent Change(DateTimeOffset time, string path) =>
        new(time, "Sintético", "", "Modificación", Severity.Information, path);
}
