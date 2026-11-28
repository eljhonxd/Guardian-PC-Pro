using Guardian.Core;
using Guardian.UI;
using Guardian.Windows;

namespace Guardian.Windows.Tests;

public sealed class FinalCandidateTests
{
    [Fact]
    public void AUniqueExecutableWithoutAnApplicationRuleIsReportedUnblocked()
    {
        string candidate = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"guardian-rule-test-{Guid.NewGuid():N}.exe");
        Assert.False(new ApplicationFirewall().Read(candidate));
    }

    [Fact]
    public void AntivirusAvailabilityIsReportedEvenWhenTheSecurityCenterApiIsMissing()
    {
        var result = AntivirusHealth.Read();
        Assert.Contains(result.State, new[] { SensorState.Available, SensorState.Partial, SensorState.Unavailable });
        if (result.State == SensorState.Unavailable) Assert.False(string.IsNullOrWhiteSpace(result.Detail));
    }

    [Fact]
    public void FirewallEnumeratesVisibleRulesWithoutElevationOrRuleChanges()
    {
        var inventory = new SystemInventory();
        var result = inventory.ReadFirewallRules(CancellationToken.None);
        Assert.True(result.State is SensorState.Available or SensorState.Partial, $"{result.State}: {result.Detail}");
        Assert.NotEmpty(result.Data);
        Assert.InRange(result.Data.Count, 1, 3_000);
        Assert.All(result.Data, rule => Assert.False(string.IsNullOrWhiteSpace(rule.Name)));
        Assert.Throws<OperationCanceledException>(() => inventory.ReadFirewallRules(new CancellationToken(true)));
    }

    [Fact]
    public void NativeToastLinksOnlyToTheTwoFixedViews()
    {
        using var reader = new StringReader(NativeAlertNotifications.ToastXml);
        var xml = System.Xml.Linq.XElement.Load(reader);
        Assert.Equal(AlertDestination.History, NativeAlertNotifications.Parse([(string)xml.Attribute("launch")!]));
        var actions = xml.Descendants("action").Select(action => NativeAlertNotifications.Parse([(string)action.Attribute("arguments")!]));
        Assert.Equal(new AlertDestination?[] { AlertDestination.History, AlertDestination.Sensors }, actions);
        Assert.Equal(AlertDestination.Sensors, NativeAlertNotifications.Parse(["guardianpcpro-local://sensores/"]));
        Assert.Equal(AlertDestination.History, NativeAlertNotifications.Parse(["guardianpcpro-local://alertas/"]));
        Assert.Null(NativeAlertNotifications.Parse(["guardianpcpro-local://sensores?path=sample"]));
        Assert.Null(NativeAlertNotifications.Parse(["guardianpcpro-local://sensores/extra"]));
        Assert.Null(NativeAlertNotifications.Parse([NativeAlertNotifications.SensorsUri, "extra"]));
    }

    [Fact]
    public async Task ExistingSessionReceivesTheFixedActionViaLocalCurrentUserPipe()
    {
        string name = $"GuardianPCPro-Test-{Guid.NewGuid():N}";
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var requested = new TaskCompletionSource<AlertDestination>(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = AlertActivationChannel.ListenAsync(name, value => requested.TrySetResult(value), lifetime.Token);
        try
        {
            await AlertActivationChannel.ForwardAsync(name, AlertDestination.Sensors);
            Assert.Equal(AlertDestination.Sensors, await requested.Task.WaitAsync(lifetime.Token));
        }
        finally
        {
            lifetime.Cancel();
            await server;
        }
    }
}
