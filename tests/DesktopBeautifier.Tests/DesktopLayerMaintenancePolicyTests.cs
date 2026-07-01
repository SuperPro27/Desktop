using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopLayerMaintenancePolicyTests
{
    [Fact]
    public void GetPeriodicInterval_DisablesPeriodicDesktopLayerMaintenance()
    {
        Assert.Null(DesktopLayerMaintenancePolicy.GetPeriodicInterval());
    }
}
