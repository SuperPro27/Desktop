using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class MonitorTopologyStabilizerTests
{
    [Fact]
    public async Task GetStableSnapshotAsync_WaitsForThreeEquivalentCompleteSamples()
    {
        var transient = CreateLayout(("left", true));
        var stable = CreateLayout(("left", false), ("main", true));
        var provider = new SequenceProvider(transient, stable, stable, stable);
        var stabilizer = new MonitorTopologyStabilizer(
            provider,
            TimeSpan.Zero,
            TimeSpan.FromSeconds(1),
            requiredConsecutiveSamples: 3);

        var result = await stabilizer.GetStableSnapshotAsync(expectedMonitorCount: 2);

        Assert.Equal("main", result.PrimaryMonitorId);
        Assert.Equal(2, result.WorkAreas.Count);
        Assert.Equal(4, provider.CallCount);
    }

    [Fact]
    public void AreEquivalent_DetectsPrimaryAndRuntimeAliasChanges()
    {
        var first = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("stable", true, 0, 0, 1920, 1040, 1, @"\\.\DISPLAY1")
        ]);
        var second = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("stable", true, 0, 0, 1920, 1040, 1, @"\\.\DISPLAY2")
        ]);

        Assert.False(MonitorTopologyStabilizer.AreEquivalent(first, second));
    }

    private static DesktopLayout CreateLayout(params (string Id, bool Primary)[] monitors)
    {
        return MonitorLayoutService.CreateLayout(monitors.Select((monitor, index) =>
            new MonitorWorkArea(
                monitor.Id,
                monitor.Primary,
                index * 1920,
                0,
                1920,
                1040,
                1,
                $@"\\.\DISPLAY{index + 1}")));
    }

    private sealed class SequenceProvider(params DesktopLayout[] layouts) : IMonitorTopologyProvider
    {
        private int _index;

        public int CallCount { get; private set; }

        public DesktopLayout GetSnapshot()
        {
            CallCount++;
            var index = Math.Min(_index, layouts.Length - 1);
            _index++;
            return layouts[index];
        }
    }
}
