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

        var complete = DesktopFenceMemberViewStateSerializer.ParseReply("ok 8 2 2 2 99 7 15 0 60", state);
        var partial = DesktopFenceMemberViewStateSerializer.ParseReply("ok 8 2 1 1 99 7 15 0 60", state);

        Assert.True(complete.Succeeded);
        Assert.Equal(99, complete.ExplorerGeneration);
        Assert.Equal(7, complete.ViewEpoch);
        Assert.False(partial.Succeeded);
    }

    [Fact]
    public void ParseReply_RejectsLeaseWhenAMemberIsStillVisible()
    {
        var state = new DesktopFenceMemberViewState(8, [@"C:\Desktop\a.txt"]);

        var result = DesktopFenceMemberViewStateSerializer.ParseReply("ok 8 1 1 1 99 7 15 1 60", state);

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.VisibleMemberCount);
    }

    [Fact]
    public void ParseStatus_ExposesReconcileLeaseWithoutTreatingItAsFailure()
    {
        var status = DesktopFenceMemberViewStateSerializer.ParseStatus("status reconciling 99 7 8 2 15 0 60");

        Assert.Equal(NativeMemberViewStatusKind.Reconciling, status.Kind);
        Assert.Equal(7, status.ViewEpoch);
        Assert.Equal(2, status.MemberCount);
    }

    [Fact]
    public void ParseReply_RejectsOldTapProtocolWithoutALease()
    {
        var state = new DesktopFenceMemberViewState(8, [@"C:\Desktop\a.txt"]);

        var result = DesktopFenceMemberViewStateSerializer.ParseReply("ok 8 1 1 1 99", state);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void ParseStatus_RejectsOldTapWithoutALease()
    {
        var status = DesktopFenceMemberViewStateSerializer.ParseStatus("ok");

        Assert.Equal(NativeMemberViewStatusKind.Failed, status.Kind);
    }
}
