using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class MonitorTopologyStabilityGateTests
{
    [Fact]
    public void TopologyRequiresThreeEqualObservationsAndFiveSeconds()
    {
        var now = DateTimeOffset.UtcNow;
        var gate = new MonitorTopologyStabilityGate(() => now);
        var layout = CreateLayout(1920, 1080);

        Assert.False(gate.Observe(layout));
        now += TimeSpan.FromSeconds(2);
        Assert.False(gate.Observe(layout));
        now += TimeSpan.FromSeconds(3);
        Assert.True(gate.Observe(layout));
    }

    [Fact]
    public void TopologyChangeRestartsStabilityWindow()
    {
        var now = DateTimeOffset.UtcNow;
        var gate = new MonitorTopologyStabilityGate(() => now);
        var first = CreateLayout(1920, 1080);
        var second = CreateLayout(2560, 1440);

        gate.Observe(first);
        now += TimeSpan.FromSeconds(5);
        gate.Observe(first);
        Assert.False(gate.Observe(second));
    }

    private static DesktopLayout CreateLayout(double width, double height) => new(
        "display-1",
        [new MonitorWorkArea("display-1", true, 0, 0, width, height)],
        new FenceBounds(0, 0, width, height),
        new FenceBounds(0, 0, width, height),
        1);
}
