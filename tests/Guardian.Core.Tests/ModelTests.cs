using Guardian.Core;

namespace Guardian.Core.Tests;

public sealed class ModelTests
{
    [Theory]
    [InlineData(" 203.0.113 ", "203.0.113.10:443")]
    [InlineData("2001:DB8", "[2001:db8::10]:443")]
    public void SearchSupportsBothAddressFamilies(string query, string endpoint) =>
        Assert.True(ObservationFilters.Matches(query, null, endpoint));

    [Fact]
    public void SettingsRejectAggressivePolling() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new GuardianSettings(IntervalSeconds: 1).Validate());

    [Fact]
    public void UnknownMemoryStaysUnknown() =>
        Assert.Null(new ProcessObservation(120, "Prueba", null, null, null, null).MemoryMiB);
}
