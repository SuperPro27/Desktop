using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class TaskbarDynamicStateChangeMonitorTests
{
    [Fact]
    public void ShouldRefreshForEvent_RefreshesForForegroundChanges()
    {
        Assert.True(TaskbarDynamicStateChangeMonitor.ShouldRefreshForEvent(
            TaskbarDynamicStateChangeMonitor.EventSystemForeground,
            objectId: 0,
            childId: 0));
    }

    [Theory]
    [InlineData(TaskbarDynamicStateChangeMonitor.EventObjectShow)]
    [InlineData(TaskbarDynamicStateChangeMonitor.EventObjectHide)]
    [InlineData(TaskbarDynamicStateChangeMonitor.EventObjectDestroy)]
    public void ShouldRefreshForEvent_RefreshesForTopLevelWindowVisibilityChanges(uint eventType)
    {
        Assert.True(TaskbarDynamicStateChangeMonitor.ShouldRefreshForEvent(
            eventType,
            objectId: TaskbarDynamicStateChangeMonitor.ObjIdWindow,
            childId: TaskbarDynamicStateChangeMonitor.ChildIdSelf));
    }

    [Fact]
    public void ShouldRefreshForEvent_IgnoresNonWindowObjectVisibilityChanges()
    {
        Assert.False(TaskbarDynamicStateChangeMonitor.ShouldRefreshForEvent(
            TaskbarDynamicStateChangeMonitor.EventObjectShow,
            objectId: -4,
            childId: TaskbarDynamicStateChangeMonitor.ChildIdSelf));
    }
}
