using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeFenceLayoutStateTests
{
    [Fact]
    public void Serialize_PreservesGenerationIdentityAndPhysicalCoordinates()
    {
        var state = new NativeFenceLayoutState(
            42,
            [new NativeFenceContentBounds("fence-one", 10, 20, 300, 400)],
            [new NativeFenceMemberPlacement(@"C:\桌面\one.txt", "fence-one", 3, 40, 50, 60, 70, 140, 160)]);

        var lines = NativeFenceLayoutStateSerializer.Serialize(state);

        Assert.Equal("V\t2\t42", lines[0]);
        Assert.StartsWith("F\t", lines[1]);
        Assert.StartsWith("I\t", lines[2]);
        Assert.DoesNotContain("桌面", lines[2]);
    }

    [Fact]
    public void ParseReply_RequiresMatchingGenerationAndCompletePositioning()
    {
        var state = new NativeFenceLayoutState(
            7,
            [],
            [new NativeFenceMemberPlacement("one", "fence", 0, 1, 2, 3, 4, 5, 6)]);

        Assert.True(NativeFenceLayoutStateSerializer.ParseReply("ok 7 1 1 1", state).Succeeded);
        Assert.False(NativeFenceLayoutStateSerializer.ParseReply("ok 6 1 1 1", state).Succeeded);
        Assert.False(NativeFenceLayoutStateSerializer.ParseReply("ok 7 1 1 0", state).Succeeded);
    }
}
