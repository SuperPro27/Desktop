using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeFenceInputRoutingTests
{
    private static readonly NativeFenceMemberPlacement Placement = new(
        "item", "fence", 0, 10, 20, 100, 200, 180, 280);

    [Theory]
    [InlineData(100, 200, true)]
    [InlineData(179, 279, true)]
    [InlineData(180, 279, false)]
    [InlineData(179, 280, false)]
    [InlineData(99, 200, false)]
    public void MemberSlot_UsesHalfOpenPhysicalBounds(int x, int y, bool expected)
    {
        Assert.Equal(expected, NativeFenceInputRouting.IsMemberSlotPoint([Placement], x, y));
    }
}
