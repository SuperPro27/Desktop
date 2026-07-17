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
        Assert.Empty(gateway.Positions);
    }

    [Fact]
    public void FullFenceDrop_AddsMemberWithoutChangingUserSize()
    {
        var config = CreateConfig();
        config.Fences[0].Width = 220;
        config.Fences[0].Height = 120;
        for (var index = 0; index < 11; index++)
        {
            config.Fences[0].Items.Add(new FenceItemConfig
            {
                Id = $"existing-{index}",
                ShellIdentity = $@"C:\Desktop\existing-{index}.txt",
                ManualOrder = index
            });
        }
        var incoming = new NativeDesktopItem(
            @"C:\Desktop\incoming.txt",
            "incoming.txt",
            new NativeDesktopPoint(700, 500));

        var committed = new ShellFenceDropMembershipService().TryCommit(
            config,
            new ShellFenceDropResult(config.Fences[0].Id, [incoming.ShellIdentity], 200, 200),
            Snapshot(incoming),
            Layout(),
            new FakeGateway(),
            new FenceMemberLayoutEngine(),
            out var error);

        Assert.True(committed, error);
        Assert.Equal(12, config.Fences[0].Items.Count);
        Assert.Equal(220, config.Fences[0].Width);
        Assert.Equal(120, config.Fences[0].Height);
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
    public void LegacyVisibilityFailure_DoesNotBlockNativeMembershipTransfer()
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
        var gateway = new FakeGateway { ShouldFailVisibility = true };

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

        Assert.True(committed);
        Assert.Empty(config.Fences[0].Items);
        Assert.Same(original, Assert.Single(config.Fences[1].Items));
        Assert.Equal(0, original.ManualOrder);
    }

    [Fact]
    public void MembershipCommit_DoesNotUseLegacyVisibilityOrPositionWrites()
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

        Assert.True(committed);
        Assert.Single(config.Fences[0].Items);
        Assert.Empty(gateway.Positions);
        Assert.Equal(0, gateway.PositionCallCount);
    }

    [Fact]
    public void PendingCommit_CanRollbackWhenExplorerRejectsLayout()
    {
        var config = CreateConfig();
        config.Fences.Add(new FenceConfig
        {
            Id = "second",
            X = 500,
            Y = 100,
            Width = 320,
            Height = 180
        });
        var original = new FenceItemConfig
        {
            ShellIdentity = @"C:\Desktop\one.txt",
            ManualOrder = 0
        };
        config.Fences[0].Items.Add(original);
        var originalHeight = config.Fences[1].Height;

        var committed = new ShellFenceDropMembershipService().TryCommit(
            config,
            new ShellFenceDropResult("second", [@"C:\Desktop\one.txt"], 600, 200),
            Snapshot(new NativeDesktopItem(
                @"C:\Desktop\one.txt",
                "one.txt",
                new NativeDesktopPoint(120, 120))),
            Layout(),
            new FakeGateway(),
            new FenceMemberLayoutEngine(),
            out var transaction,
            out var error);

        Assert.True(committed, error);
        Assert.NotNull(transaction);
        Assert.Empty(config.Fences[0].Items);
        Assert.Single(config.Fences[1].Items);

        transaction.Revert();

        Assert.Same(original, Assert.Single(config.Fences[0].Items));
        Assert.Empty(config.Fences[1].Items);
        Assert.Equal(originalHeight, config.Fences[1].Height);
        Assert.Equal(0, original.ManualOrder);
    }

    [Fact]
    public void SameFenceDrop_UpdatesManualOrderFromDropSlot()
    {
        var config = CreateConfig();
        foreach (var (identity, order) in new[]
                 {
                     (@"C:\Desktop\one.txt", 0),
                     (@"C:\Desktop\two.txt", 1),
                     (@"C:\Desktop\three.txt", 2)
                 })
        {
            config.Fences[0].Items.Add(new FenceItemConfig
            {
                ShellIdentity = identity,
                DisplayName = Path.GetFileName(identity),
                ManualOrder = order
            });
        }
        var snapshot = Snapshot(
            new NativeDesktopItem(@"C:\Desktop\one.txt", "one.txt", new NativeDesktopPoint(100, 100)),
            new NativeDesktopItem(@"C:\Desktop\two.txt", "two.txt", new NativeDesktopPoint(180, 100)),
            new NativeDesktopItem(@"C:\Desktop\three.txt", "three.txt", new NativeDesktopPoint(260, 100)));

        var committed = new ShellFenceDropMembershipService().TryCommit(
            config,
            new ShellFenceDropResult(config.Fences[0].Id, [@"C:\Desktop\three.txt"], 112, 150),
            snapshot,
            Layout(),
            new FakeGateway(),
            new FenceMemberLayoutEngine(),
            out var error);

        Assert.True(committed, error);
        Assert.Equal(
            [@"C:\Desktop\three.txt", @"C:\Desktop\one.txt", @"C:\Desktop\two.txt"],
            config.Fences[0].Items.OrderBy(item => item.ManualOrder).Select(item => item.ShellIdentity));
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
