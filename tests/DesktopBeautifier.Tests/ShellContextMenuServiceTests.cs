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

    [Fact]
    public void CustomCommands_IncludeRename()
    {
        Assert.Equal("重命名", ShellContextMenuService.CustomCommands.RenameLabel);
        Assert.True(ShellContextMenuService.CustomCommands.RenameCommandId > 0);
    }

    [Fact]
    public void CustomCommands_InsertRenameBelowOpenCommand()
    {
        Assert.Equal(1u, ShellContextMenuService.CustomCommands.RenameInsertPosition);
        Assert.Equal(2u, ShellContextMenuService.CustomCommands.SeparatorInsertPosition);
    }
}
