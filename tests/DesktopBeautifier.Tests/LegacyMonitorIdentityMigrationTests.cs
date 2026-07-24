using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class LegacyMonitorIdentityMigrationTests
{
    [Fact]
    public void Migrate_WhenDisplayAliasesSwap_RestoresSavedPrimaryContentToCurrentPrimary()
    {
        var config = AppConfig.CreateDefault();
        config.MonitorLayout = new MonitorLayoutConfig
        {
            PrimaryMonitorId = @"\\.\DISPLAY1",
            WorkAreas =
            [
                new MonitorWorkAreaConfig
                {
                    MonitorId = @"\\.\DISPLAY2",
                    X = -2560,
                    Width = 2560,
                    Height = 1392
                },
                new MonitorWorkAreaConfig
                {
                    MonitorId = @"\\.\DISPLAY1",
                    X = 0,
                    Width = 2560,
                    Height = 1392
                }
            ]
        };
        config.Fences[0].MonitorId = @"\\.\DISPLAY1";
        config.DesktopItemLayouts.Add(new DesktopItemLayoutConfig
        {
            MonitorId = @"\\.\DISPLAY2"
        });
        var current = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea(
                "stable-left",
                false,
                -2560,
                0,
                2560,
                1392,
                1,
                @"\\.\DISPLAY1",
                "display-config-target"),
            new MonitorWorkArea(
                "stable-main",
                true,
                0,
                0,
                2560,
                1392,
                1,
                @"\\.\DISPLAY2",
                "display-config-target")
        ]);

        var changed = LegacyMonitorIdentityMigration.Migrate(config, current);

        Assert.True(changed);
        Assert.Equal("stable-main", config.Fences[0].MonitorId);
        Assert.Equal("stable-left", config.DesktopItemLayouts[0].MonitorId);
        Assert.Equal("stable-main", config.MonitorLayout.PrimaryMonitorId);
        Assert.Equal(1, config.MonitorLayout.IdentityVersion);
    }

    [Fact]
    public void Migrate_WhenAlreadyCurrent_IsIdempotent()
    {
        var config = AppConfig.CreateDefault();
        config.MonitorLayout.IdentityVersion = LegacyMonitorIdentityMigration.CurrentIdentityVersion;
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("stable-main", true, 0, 0, 1920, 1040)
        ]);

        Assert.False(LegacyMonitorIdentityMigration.Migrate(config, layout));
    }

    [Fact]
    public void Migrate_WhenStableIdentityIsUnavailable_DoesNotCommitRuntimeAliases()
    {
        var config = AppConfig.CreateDefault();
        config.MonitorLayout.PrimaryMonitorId = @"\\.\DISPLAY1";
        config.MonitorLayout.WorkAreas.Add(new MonitorWorkAreaConfig
        {
            MonitorId = @"\\.\DISPLAY1",
            Width = 1920,
            Height = 1040
        });
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea(
                @"\\.\DISPLAY1",
                true,
                0,
                0,
                1920,
                1040,
                1,
                @"\\.\DISPLAY1",
                "runtime-device-name")
        ]);

        Assert.False(LegacyMonitorIdentityMigration.Migrate(config, layout));
        Assert.Equal(0, config.MonitorLayout.IdentityVersion);
        Assert.Equal(@"\\.\DISPLAY1", config.MonitorLayout.PrimaryMonitorId);
    }
}
