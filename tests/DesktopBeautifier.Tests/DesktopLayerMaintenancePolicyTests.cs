using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopLayerMaintenancePolicyTests
{
    [Fact]
    public void GetPeriodicInterval_RepairsShowDesktopAndWallpaperEngineZOrder()
    {
        Assert.Null(DesktopLayerMaintenancePolicy.GetPeriodicInterval());
    }
}
