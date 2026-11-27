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

    private static SecurityEvent Change(DateTimeOffset time, string path) =>
        new(time, "Sintético", "", "Modificación", Severity.Information, path);
}
