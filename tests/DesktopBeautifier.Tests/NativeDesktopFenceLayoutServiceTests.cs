using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeDesktopFenceLayoutServiceTests
{
    [Fact]
    public void CreateLayout_PlacesAssignedNativeItemsInsideFenceGrid()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 20;
        config.Fences[0].Y = 30;
        config.Fences[0].Width = 300;
        config.Fences[0].Height = 220;
        config.Fences[0].Items.Add(Item("one", 0));

        var result = new FenceMemberLayoutEngine().CreateLayout(
            config,
            Snapshot(new NativeDesktopItem("one", "one.txt", new NativeDesktopPoint(900, 600))),
            Layout());

        var position = Assert.Single(result.Positions).Value;
        Assert.Equal(30, position.X);
        Assert.Equal(76, position.Y);
        Assert.Empty(result.OverflowByFence);
    }

    [Fact]
    public void CreateLayout_ManualOrderIsIndependentFromConfigListOrder()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 20;
        config.Fences[0].Y = 30;
        config.Fences[0].Items.Add(Item("second", 1));
        config.Fences[0].Items.Add(Item("first", 0));
        var snapshot = Snapshot(
            new NativeDesktopItem("first", "first", new NativeDesktopPoint(0, 0)),
            new NativeDesktopItem("second", "second", new NativeDesktopPoint(0, 80)));

        var result = new FenceMemberLayoutEngine().CreateLayout(config, snapshot, Layout());

        Assert.True(result.Positions["first"].X < result.Positions["second"].X);
    }

    [Fact]
    public void CreateLayout_ReportsOverflowWithoutDroppingMembership()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].Width = 220;
        config.Fences[0].Height = 120;
        for (var index = 0; index < 4; index++)
        {
            config.Fences[0].Items.Add(Item(index.ToString(), index));
        }

        var snapshot = Snapshot(config.Fences[0].Items.Select((item, index) =>
            new NativeDesktopItem(item.ShellIdentity!, item.DisplayName, new NativeDesktopPoint(index * 80, 0))).ToArray());
        var result = new FenceMemberLayoutEngine().CreateLayout(config, snapshot, Layout());

        Assert.Empty(result.Positions);
        Assert.Equal(4, result.OverflowByFence["default"]);
        Assert.Equal(4, config.Fences[0].Items.Count);
    }

    [Fact]
    public void CreateLayout_OverflowNeverChangesUserFenceGeometry()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 125;
        config.Fences[0].Y = 75;
        config.Fences[0].Width = 220;
        config.Fences[0].Height = 120;
        for (var index = 0; index < 11; index++)
        {
            config.Fences[0].Items.Add(Item(index.ToString(), index));
        }
        var snapshot = Snapshot(config.Fences[0].Items.Select((item, index) =>
            new NativeDesktopItem(item.ShellIdentity!, item.DisplayName, new NativeDesktopPoint(index * 80, 0))).ToArray());

        var result = new FenceMemberLayoutEngine().CreateLayout(config, snapshot, Layout());

        Assert.Equal(125, config.Fences[0].X);
        Assert.Equal(75, config.Fences[0].Y);
        Assert.Equal(220, config.Fences[0].Width);
        Assert.Equal(120, config.Fences[0].Height);
        Assert.Equal(11, config.Fences[0].Items.Count);
        Assert.Equal(11, result.OverflowByFence["default"]);
    }

    [Fact]
    public void MigrateShellIdentities_MatchesExistingPathWithoutDroppingMetadata()
    {
        var config = AppConfig.CreateDefault();
        var item = new FenceItemConfig
        {
            Path = @"C:\Desktop\Game.lnk",
            DisplayName = "Game",
            CoverImagePath = @"C:\Covers\game.png"
        };
        config.Fences[0].Items.Add(item);
        var snapshot = Snapshot(new NativeDesktopItem(
            @"C:\Desktop\Game.lnk",
            "Game",
            new NativeDesktopPoint(0, 0)));

        var changed = NativeDesktopFenceLayoutService.MigrateShellIdentities(config, snapshot);

        Assert.True(changed);
        Assert.Equal(@"C:\Desktop\Game.lnk", item.ShellIdentity);
        Assert.Equal(@"C:\Covers\game.png", item.CoverImagePath);
    }

    [Fact]
    public void MigrateShellIdentities_DuplicateExplorerItemsDoNotCrashMigration()
    {
        var config = AppConfig.CreateDefault();
        var item = new FenceItemConfig { Path = @"C:\Desktop\Game.lnk" };
        config.Fences[0].Items.Add(item);
        var snapshot = Snapshot(
            new NativeDesktopItem(@"C:\Desktop\Game.lnk", "Game", new NativeDesktopPoint(0, 0)),
            new NativeDesktopItem(@"C:\Desktop\Game.lnk", "Game duplicate", new NativeDesktopPoint(80, 0)));

        var changed = NativeDesktopFenceLayoutService.MigrateShellIdentities(config, snapshot);

        Assert.True(changed);
        Assert.Equal(@"C:\Desktop\Game.lnk", item.ShellIdentity);
    }

    private static FenceItemConfig Item(string identity, int order) => new()
    {
        ShellIdentity = identity,
        DisplayName = identity,
        ManualOrder = order
    };

    private static NativeDesktopSnapshot Snapshot(params NativeDesktopItem[] items) => new(
        items,
        new NativeDesktopPoint(80, 80),
        new NativeDesktopPoint(0, 0),
        false);

    private static DesktopLayout Layout() => MonitorLayoutService.CreateLayout(
        [new MonitorWorkArea("primary", true, 0, 0, 1920, 1080, 1)]);
}
