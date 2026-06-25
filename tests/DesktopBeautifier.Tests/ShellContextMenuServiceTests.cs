using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellContextMenuServiceTests
{
    [Fact]
    public void PopupPolicy_RequiresForegroundOwnerBeforeShowingMenu()
    {
        Assert.True(ShellContextMenuService.PopupPolicy.RequiresForegroundOwner);
    }

    [Fact]
    public void PopupPolicy_PostsNullMessageAfterMenuCloses()
    {
        Assert.Equal(0, ShellContextMenuService.PopupPolicy.AfterCloseMessage);
    }
}
