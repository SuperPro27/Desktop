using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellFenceDropTargetServiceTests
{
    [Theory]
    [InlineData(4, 4)]
    [InlineData(5, 4)]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    [InlineData(0, 0)]
    public void ChooseNonDestructiveEffect_NeverChoosesMove(int allowed, int expected)
    {
        Assert.Equal(expected, ShellFenceDropTargetService.ChooseNonDestructiveEffect(allowed));
    }
}
