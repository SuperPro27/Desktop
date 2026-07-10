using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ContextMenuCoordinatorTests
{
    [Fact]
    public void Show_ReplacesPreviousMenuAndCloseOnlyClosesActiveKind()
    {
        var coordinator = new ContextMenuCoordinator();

        Assert.Equal(DesktopContextMenuKind.None, coordinator.Show(DesktopContextMenuKind.Fence));
        Assert.Equal(DesktopContextMenuKind.Fence, coordinator.Show(DesktopContextMenuKind.Desktop));
        Assert.False(coordinator.Close(DesktopContextMenuKind.Fence));
        Assert.True(coordinator.Close(DesktopContextMenuKind.Desktop));
        Assert.Equal(DesktopContextMenuKind.None, coordinator.ActiveKind);
    }
}
