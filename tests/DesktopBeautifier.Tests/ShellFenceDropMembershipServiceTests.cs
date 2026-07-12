using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellFenceDropMembershipServiceTests
{
    [Fact]
    public void DropDesktopItem_AddsUniqueMemberAndStoresUnfencedPosition()
    {
        var config = CreateConfig();
        var gateway = new FakeGateway();
        var snapshot = Snapshot(
            new NativeDesktopItem(@"C:\Desktop\one.txt", "one.txt", new NativeDesktopPoint(700, 500)));
        var drop = new ShellFenceDropResult(
            config.Fences[0].Id,
            [@"C:\Desktop\one.txt"],
            200,
            200);

        var committed = new ShellFenceDropMembershipService().TryCommit(
            config, drop, snapshot, Layout(), gateway, new FenceMemberLayoutEngine(), out var error);

        Assert.True(committed, error);
        var member = Assert.Single(config.Fences[0].Items);
        Assert.Equal(700, member.LastUnfencedX);
        Assert.Equal(500, member.LastUnfencedY);
        Assert.NotEmpty(gateway.Positions);
    }

    [Fact]
    public void DropExistingMember_TransfersAtomicallyToTargetFence()
    {
        var config = CreateConfig();
        config.Fences.Add(new FenceConfig
        {
            Id = "second",
            X = 500,
            Y = 100,
            Width = 320,
            Height = 300
        });
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            ShellIdentity = @"C:\Desktop\one.txt",
            ManualOrder = 0,
            LastUnfencedX = 42,
            LastUnfencedY = 84
        });
        var snapshot = Snapshot(
            new NativeDesktopItem(@"C:\Desktop\one.txt", "one.txt", new NativeDesktopPoint(120, 120)));

        var committed = new ShellFenceDropMembershipService().TryCommit(
            config,
            new ShellFenceDropResult("second", [@"C:\Desktop\one.txt"], 600, 200),
            snapshot,
            Layout(),
            new FakeGateway(),
            new FenceMemberLayoutEngine(),
            out var error);

        Assert.True(committed, error);
        Assert.Empty(config.Fences[0].Items);
        var member = Assert.Single(config.Fences[1].Items);
        Assert.Equal(42, member.LastUnfencedX);
        Assert.Equal(84, member.LastUnfencedY);
    }

    [Fact]
    public void NativeFailure_RestoresMembershipAndOrder()
    {
        var config = CreateConfig();
        var original = new FenceItemConfig
        {
            ShellIdentity = @"C:\Desktop\one.txt",
            ManualOrder = 7
        };
        config.Fences[0].Items.Add(original);
        config.Fences.Add(new FenceConfig
        {
            Id = "second",
            X = 500,
            Y = 100,
            Width = 320,
            Height = 300
        });
        var gateway = new FakeGateway { ShouldFail = true };

        var committed = new ShellFenceDropMembershipService().TryCommit(
            config,
            new ShellFenceDropResult("second", [@"C:\Desktop\one.txt"], 600, 200),
            Snapshot(new NativeDesktopItem(
                @"C:\Desktop\one.txt",
                "one.txt",
                new NativeDesktopPoint(120, 120))),
            Layout(),
            gateway,
            new FenceMemberLayoutEngine(),
            out _);

        Assert.False(committed);
        Assert.Same(original, Assert.Single(config.Fences[0].Items));
        Assert.Equal(7, original.ManualOrder);
        Assert.Empty(config.Fences[1].Items);
    }

    [Fact]
    public void VisibilityFailure_RestoresMembershipAndOriginalDesktopPosition()
    {
        var config = CreateConfig();
        var originalPosition = new NativeDesktopPoint(700, 500);
        var gateway = new FakeGateway { ShouldFailVisibility = true };

        var committed = new ShellFenceDropMembershipService().TryCommit(
            config,
            new ShellFenceDropResult(config.Fences[0].Id, [@"C:\Desktop\one.txt"], 200, 200),
            Snapshot(new NativeDesktopItem(@"C:\Desktop\one.txt", "one.txt", originalPosition)),
            Layout(),
            gateway,
            new FenceMemberLayoutEngine(),
            out _);

        Assert.False(committed);
        Assert.Empty(config.Fences[0].Items);
        Assert.Equal(originalPosition, gateway.Positions[@"C:\Desktop\one.txt"]);
        Assert.Equal(2, gateway.PositionCallCount);
    }

    private static AppConfig CreateConfig()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 100;
        config.Fences[0].Y = 100;
        config.Fences[0].Width = 320;
        config.Fences[0].Height = 300;
        return config;
    }

    private static NativeDesktopSnapshot Snapshot(params NativeDesktopItem[] items) => new(
        items,
        new NativeDesktopPoint(80, 80),
        new NativeDesktopPoint(0, 0),
        false);

    private static DesktopLayout Layout() => MonitorLayoutService.CreateLayout(
        [new MonitorWorkArea("primary", true, 0, 0, 1920, 1080, 1)]);

    private sealed class FakeGateway : INativeDesktopGateway
    {
        public string? LastError => ShouldFail || ShouldFailVisibility ? "native failed" : null;
        public bool ShouldFail { get; init; }
        public bool ShouldFailVisibility { get; init; }
        public int PositionCallCount { get; private set; }
        public IReadOnlyDictionary<string, NativeDesktopPoint> Positions { get; private set; } =
            new Dictionary<string, NativeDesktopPoint>();

        public bool TryGetSnapshot(out NativeDesktopSnapshot snapshot)
        {
            snapshot = Snapshot();
            return true;
        }

        public bool TryEnableManualPositioning() => true;

        public bool TrySetItemsVisible(IReadOnlyCollection<string> identities, bool visible) => !ShouldFailVisibility;

        public bool TryPositionItems(IReadOnlyDictionary<string, NativeDesktopPoint> positions)
        {
            PositionCallCount++;
            Positions = positions;
            return !ShouldFail;
        }
    }
}
