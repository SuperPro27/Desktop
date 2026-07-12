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
            [new NativeFenceMemberPlacement(@"C:\桌面\one.txt", "fence-one", 3, 40, 50, 60, 70, 140, 160)],
            [new NativeDesktopLoosePlacement(@"C:\桌面\two.txt", 200, 250)]);

        var lines = NativeFenceLayoutStateSerializer.Serialize(state);

        Assert.Equal("V\t3\t42", lines[0]);
        Assert.StartsWith("F\t", lines[1]);
        Assert.StartsWith("M\t", lines[2]);
        Assert.StartsWith("L\t", lines[3]);
        Assert.DoesNotContain("桌面", lines[2]);
    }

    [Fact]
    public void ParseReply_RequiresMatchingGenerationAndCompletePositioning()
    {
        var state = new NativeFenceLayoutState(
            7,
            [],
            [new NativeFenceMemberPlacement("one", "fence", 0, 1, 2, 3, 4, 5, 6)],
            [new NativeDesktopLoosePlacement("two", 7, 8)]);

        Assert.True(NativeFenceLayoutStateSerializer.ParseReply("ok 7 2 2 2", state).Succeeded);
        Assert.False(NativeFenceLayoutStateSerializer.ParseReply("ok 6 2 2 2", state).Succeeded);
        Assert.False(NativeFenceLayoutStateSerializer.ParseReply("ok 7 2 2 1", state).Succeeded);
    }
}
