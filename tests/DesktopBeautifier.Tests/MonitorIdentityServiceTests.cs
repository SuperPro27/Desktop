using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class MonitorIdentityServiceTests
{
    [Fact]
    public void CreateStableId_SameTargetPath_IsStableAcrossRuntimeNameChanges()
    {
        var first = MonitorIdentityService.CreateStableId(
            0x1234,
            0x5678,
            @"\\?\DISPLAY#DEL1234#INSTANCE",
            @"\\.\DISPLAY1");
        var second = MonitorIdentityService.CreateStableId(
            0x1234,
            0x5678,
            @"\\?\display#del1234#instance",
            @"\\.\DISPLAY2");

        Assert.Equal(first, second);
        Assert.StartsWith("monitor:1234:5678:", first);
    }

    [Fact]
    public void CreateStableId_WithoutTargetPath_UsesRuntimeFallback()
    {
        var stableId = MonitorIdentityService.CreateStableId(0, 0, string.Empty, @"\\.\DISPLAY1");

        Assert.StartsWith("runtime:", stableId);
    }

    [Fact]
    public void GetCurrentLayout_OnWindows_ProvidesRuntimeAndPersistentIdentities()
    {
        var layout = new MonitorLayoutService().GetCurrentLayout();

        Assert.NotEmpty(layout.WorkAreas);
        Assert.All(layout.WorkAreas, area =>
        {
            Assert.False(string.IsNullOrWhiteSpace(area.RuntimeDeviceName));
            Assert.False(string.IsNullOrWhiteSpace(area.MonitorId));
            Assert.False(string.IsNullOrWhiteSpace(area.IdentitySource));
        });
        Assert.Contains(layout.WorkAreas, area => area.IdentitySource == "display-config-target");
    }
}
