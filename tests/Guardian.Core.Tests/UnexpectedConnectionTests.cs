using Guardian.Core;
using Guardian.ThreatDetection;

namespace Guardian.Core.Tests;

public sealed class UnexpectedConnectionTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
    private static readonly string Executable = Path.Combine(Path.GetTempPath(), "guardian-sample.exe");
    private const string Expected = "192.0.2.1:443";
    private const string Unlisted = "192.0.2.2:443";

    [Theory]
    [InlineData("192.0.2.1", false)]
    [InlineData("192.0.2.1:0", false)]
    [InlineData("0.0.0.0:443", false)]
    [InlineData("example.invalid:443", false)]
    [InlineData("[2001:db8::3]:443", true)]
    public void ReferencesAcceptOnlyConcreteNumericEndpoints(string text, bool valid)
    {
        Assert.Equal(valid, ConnectionReference.TryEndpoint(text, out _));
    }

    [Fact]
    public void ReviewRequiresContinuityAndUsesTheConfiguredReference()
    {
        var rule = new UnexpectedConnectionRule();
        var sample = Result(SensorState.Available, Tcp(Expected), Tcp(Unlisted), Tcp("127.0.0.1:443"),
            Tcp("192.0.2.3:443") with { Protocol = "UDPv4" }, Tcp("192.0.2.4:443") with { OwnerStartedUtc = null });
        Assert.Empty(Evaluate(rule, 0, sample));
        var alert = Assert.Single(Evaluate(rule, 5, sample));
        Assert.Equal(Severity.Review, alert.Severity);
        Assert.Contains(Unlisted, alert.Evidence);
        Assert.DoesNotContain(Expected, alert.Evidence);
        Assert.DoesNotContain("127.0.0.1", alert.Evidence);
        Assert.DoesNotContain("192.0.2.3", alert.Evidence);
        Assert.DoesNotContain("192.0.2.4", alert.Evidence);
        Assert.Empty(Evaluate(rule, 10, sample));
        Assert.Empty(Evaluate(rule, 15, sample, references: [new(Executable, [Expected, Unlisted])]));
    }

    [Fact]
    public void PidReuseAndPartialSamplesDoNotProveContinuity()
    {
        var rule = new UnexpectedConnectionRule();
        var sample = Result(SensorState.Available, Tcp(Unlisted));
        ProcessObservation replacement = new(42, "sample", Start.AddSeconds(1), Executable, null, null);
        var reused = Result(SensorState.Available, Tcp(Unlisted) with { OwnerStartedUtc = replacement.StartedUtc });

        Assert.Empty(Evaluate(rule, 0, sample));
        Assert.Empty(Evaluate(rule, 5, reused, replacement));
        Assert.Empty(Evaluate(rule, 10, reused with { State = SensorState.Partial }, replacement));
        Assert.Empty(Evaluate(rule, 15, reused, replacement));
        Assert.Single(Evaluate(rule, 20, reused, replacement));
    }

    [Fact]
    public void NormalizationDeduplicatesMappedIpv4Addresses()
    {
        Assert.Equal([Expected], ConnectionReference.Parse($"{Expected}\n[::ffff:192.0.2.1]:443"));
    }

    private static IReadOnlyList<SecurityEvent> Evaluate(UnexpectedConnectionRule rule, int elapsed,
        SensorResult<IReadOnlyList<ConnectionObservation>> sample, ProcessObservation? process = null,
        IReadOnlyList<ConnectionReference>? references = null) =>
        rule.Evaluate(Start.AddSeconds(elapsed), 5, references ?? [new(Executable, [Expected])],
            [process ?? new(42, "sample", Start, Executable, null, null)], sample);

    private static ConnectionObservation Tcp(string endpoint) =>
        new(42, "TCPv4", "192.0.2.10:50200", endpoint, "Establecida", OwnerStartedUtc: Start);

    private static SensorResult<IReadOnlyList<ConnectionObservation>> Result(SensorState state, params ConnectionObservation[] rows) =>
        new(rows, state, "Prueba sintética");
}
