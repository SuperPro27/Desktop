using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeFenceMembershipControllerTests
{
    [Fact]
    public void DragUnassignedItemIntoFence_CreatesPersistentMembership()
    {
        var config = CreateConfig();
        var controller = new NativeFenceMembershipController();
        var before = Snapshot(new NativeDesktopPoint(10, 10));
        var drag = Assert.IsType<FenceDragTransaction>(controller.BeginDrag(config, before, 20, 20));
        var after = Snapshot(new NativeDesktopPoint(150, 150));

        var change = Assert.IsType<FenceMembershipChange>(controller.CompleteDrag(
            config, drag, after, Layout(), 150, 150));
        change.Apply();

        var member = Assert.Single(config.Fences[0].Items);
        Assert.Equal(@"C:\Desktop\one.txt", member.ShellIdentity);
        Assert.Equal(10, member.LastUnfencedX);
        Assert.Equal(10, member.LastUnfencedY);
    }

    [Fact]
    public void ExistingMemberMovedByLayout_DoesNotChangeMembershipWithoutDragTransaction()
    {
        var config = CreateConfig();
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            ShellIdentity = @"C:\Desktop\one.txt",
            ManualOrder = 0
        });

        var engine = new FenceMemberLayoutEngine();
        _ = engine.CreateLayout(config, Snapshot(new NativeDesktopPoint(900, 700)), Layout());

        Assert.Single(config.Fences[0].Items);
    }

    [Fact]
    public void TransferBetweenOverlappingFences_UsesTopmostFence()
    {
        var config = CreateConfig();
        config.Fences.Add(new FenceConfig
        {
            Id = "top",
            X = 100,
            Y = 100,
            Width = 300,
            Height = 220
        });
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            ShellIdentity = @"C:\Desktop\one.txt",
            ManualOrder = 0
        });
        var controller = new NativeFenceMembershipController();
        var before = Snapshot(new NativeDesktopPoint(120, 120));
        var drag = Assert.IsType<FenceDragTransaction>(controller.BeginDrag(config, before, 130, 130));
        var after = Snapshot(new NativeDesktopPoint(200, 200));

        var change = Assert.IsType<FenceMembershipChange>(controller.CompleteDrag(
            config, drag, after, Layout(), 200, 200));
        change.Apply();

        Assert.Empty(config.Fences[0].Items);
        Assert.Single(config.Fences[1].Items);
    }

    [Fact]
    public void NativeFailureRollback_RestoresOriginalMembership()
    {
        var config = CreateConfig();
        var item = new FenceItemConfig { ShellIdentity = @"C:\Desktop\one.txt" };
        config.Fences[0].Items.Add(item);
        var change = new FenceMembershipChange(config, null, item);

        change.Apply();
        Assert.Empty(config.Fences[0].Items);
        change.Revert();

        Assert.Same(item, Assert.Single(config.Fences[0].Items));
    }

    private static AppConfig CreateConfig()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 100;
        config.Fences[0].Y = 100;
        config.Fences[0].Width = 300;
        config.Fences[0].Height = 220;
        return config;
    }

    private static NativeDesktopSnapshot Snapshot(NativeDesktopPoint point) => new(
        [new NativeDesktopItem(@"C:\Desktop\one.txt", "one.txt", point)],
        new NativeDesktopPoint(80, 80),
        new NativeDesktopPoint(0, 0),
        false);

    private static DesktopLayout Layout() => MonitorLayoutService.CreateLayout(
        [new MonitorWorkArea("primary", true, 0, 0, 1920, 1080, 1)]);
}
