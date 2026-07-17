using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopFenceMemberViewStateTests
{
    [Fact]
    public void Serialize_NormalizesSortsAndDeduplicatesIdentities()
    {
        var state = new DesktopFenceMemberViewState(
            4,
            [@"C:/Desktop/B.txt", @"C:\Desktop\a.txt", @"C:\Desktop\A.txt"]);

        var lines = DesktopFenceMemberViewStateSerializer.Serialize(state);

        Assert.Equal("V\t4\t4", lines[0]);
        Assert.Equal(3, lines.Count);
    }

    [Fact]
    public void ParseReply_RequiresCompleteMatchAndRemoval()
    {
        var state = new DesktopFenceMemberViewState(8, [@"C:\Desktop\a.txt", @"C:\Desktop\b.txt"]);

        var complete = DesktopFenceMemberViewStateSerializer.ParseReply("ok 8 2 2 2 99", state);
        var partial = DesktopFenceMemberViewStateSerializer.ParseReply("ok 8 2 1 1 99", state);

        Assert.True(complete.Succeeded);
        Assert.Equal(99, complete.ExplorerGeneration);
        Assert.False(partial.Succeeded);
    }
}
