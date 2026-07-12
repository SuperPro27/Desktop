using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMemberReleaseServiceTests
{
    [Fact]
    public void Release_ShowsAndPositionsBeforeRemovingMembership()
    {
        var config = CreateConfig(out var fence, out var item);
        var gateway = new FakeGateway();
        var target = new NativeDesktopPoint(640, 480);

        var released = new FenceMemberReleaseService().TryRelease(
            config, fence.Id, item.Id, target, gateway, out var error);

        Assert.True(released, error);
        Assert.Empty(fence.Items);
        Assert.Equal(["show", "position"], gateway.Operations);
        Assert.Equal(target, gateway.Positions[item.ShellIdentity!]);
    }

    [Fact]
    public void PositionFailure_RehidesAndPreservesMembership()
    {
        var config = CreateConfig(out var fence, out var item);
        var gateway = new FakeGateway { FailPosition = true };

        var released = new FenceMemberReleaseService().TryRelease(
            config, fence.Id, item.Id, new NativeDesktopPoint(640, 480), gateway, out _);

        Assert.False(released);
        Assert.Same(item, Assert.Single(fence.Items));
        Assert.Equal(["show", "position", "hide"], gateway.Operations);
    }

    private static AppConfig CreateConfig(out FenceConfig fence, out FenceItemConfig item)
    {
        var config = AppConfig.CreateDefault();
        fence = config.Fences[0];
        item = new FenceItemConfig { ShellIdentity = @"C:\Desktop\one.txt" };
        fence.Items.Add(item);
        return config;
    }

    private sealed class FakeGateway : INativeDesktopGateway
    {
        public string? LastError => FailPosition ? "position failed" : null;
        public bool FailPosition { get; init; }
        public List<string> Operations { get; } = [];
        public IReadOnlyDictionary<string, NativeDesktopPoint> Positions { get; private set; } =
            new Dictionary<string, NativeDesktopPoint>();

        public bool TryGetSnapshot(out NativeDesktopSnapshot snapshot)
        {
            snapshot = new NativeDesktopSnapshot([], new NativeDesktopPoint(0, 0), new NativeDesktopPoint(0, 0), false);
            return true;
        }

        public bool TryEnableManualPositioning() => true;

        public bool TryPositionItems(IReadOnlyDictionary<string, NativeDesktopPoint> positions)
        {
            Operations.Add("position");
            Positions = positions;
            return !FailPosition;
        }

        public bool TrySetItemsVisible(IReadOnlyCollection<string> identities, bool visible)
        {
            Operations.Add(visible ? "show" : "hide");
            return true;
        }
    }
}
