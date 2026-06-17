using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopIconRecoveryControllerTests
{
    [Fact]
    public void Tick_ReappliesHiddenStateWhenEnabled()
    {
        var applyCount = 0;
        var controller = new DesktopIconRecoveryController(() => applyCount++);

        controller.Enable();
        controller.Tick();

        Assert.Equal(1, applyCount);
    }

    [Fact]
    public void Tick_DoesNothingWhenDisabled()
    {
        var applyCount = 0;
        var controller = new DesktopIconRecoveryController(() => applyCount++);

        controller.Tick();

        Assert.Equal(0, applyCount);
    }

    [Fact]
    public void Disable_StopsFutureReapply()
    {
        var applyCount = 0;
        var controller = new DesktopIconRecoveryController(() => applyCount++);

        controller.Enable();
        controller.Disable();
        controller.Tick();

        Assert.Equal(0, applyCount);
    }
}
