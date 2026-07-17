using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class AppConfigMigratorTests
{
    [Fact]
    public void Migrate_WhenVersionOne_ClearsLegacyItemsAndLeavesNativeIconsVisible()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 1;
        config.HideNativeDesktopIcons = false;
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Id = "legacy-item",
            Kind = "file",
            Path = "C:/Temp/legacy.txt",
            DisplayName = "legacy.txt"
        });

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(AppConfigMigrator.CurrentVersion, config.Version);
        Assert.False(config.HideNativeDesktopIcons);
        Assert.Empty(config.Fences[0].Items);
    }

    [Fact]
    public void Migrate_WhenVersionTwo_OnlyUpdatesSchemaVersion()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 2;
        config.HideNativeDesktopIcons = false;
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Id = "kept-item",
            Kind = "file",
            Path = "C:/Temp/kept.txt",
            DisplayName = "kept.txt"
        });

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(AppConfigMigrator.CurrentVersion, config.Version);
        Assert.False(config.HideNativeDesktopIcons);
        Assert.Single(config.Fences[0].Items);
    }

    [Fact]
    public void Migrate_WhenCurrentVersion_ReturnsFalse()
    {
        var config = AppConfig.CreateDefault();
        config.Version = AppConfigMigrator.CurrentVersion;

        var changed = AppConfigMigrator.Migrate(config);

        Assert.False(changed);
        Assert.Equal(AppConfigMigrator.CurrentVersion, config.Version);
    }

    [Fact]
    public void Migrate_WhenVersionThree_RebuildsMonitorSnapshotWithoutScalingFenceBounds()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 3;
        config.Fences[0].MonitorId = @"\\.\DISPLAY2";
        config.Fences[0].X = 125;
        config.Fences[0].Y = 80;
        config.Fences[0].Width = 360;
        config.Fences[0].Height = 240;
        config.MonitorLayout.PrimaryMonitorId = @"\\.\DISPLAY1";
        config.MonitorLayout.WorkAreas.Add(new MonitorWorkAreaConfig
        {
            MonitorId = @"\\.\DISPLAY1",
            Width = 6400,
            Height = 3808,
            DpiScale = 1
        });

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(AppConfigMigrator.CurrentVersion, config.Version);
        Assert.Empty(config.MonitorLayout.WorkAreas);
        Assert.Equal(125, config.Fences[0].X);
        Assert.Equal(80, config.Fences[0].Y);
        Assert.Equal(360, config.Fences[0].Width);
        Assert.Equal(240, config.Fences[0].Height);
        Assert.Equal(@"\\.\DISPLAY2", config.Fences[0].MonitorId);
    }

    [Fact]
    public void Migrate_WhenVersionFour_AddsShellIdentityAndShowsNativeIcons()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 4;
        config.HideNativeDesktopIcons = true;
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Path = @"C:\Desktop\kept.txt",
            DisplayName = "kept.txt"
        });

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(9, config.Version);
        Assert.False(config.HideNativeDesktopIcons);
        Assert.Equal(@"C:\Desktop\kept.txt", config.Fences[0].Items[0].ShellIdentity);
    }

    [Fact]
    public void Migrate_WhenCurrentFenceListIsEmpty_PreservesExplicitEmptyLayout()
    {
        var config = AppConfig.CreateDefault();
        config.Fences.Clear();

        var changed = AppConfigMigrator.Migrate(config);

        Assert.False(changed);
        Assert.Empty(config.Fences);
    }

    [Fact]
    public void Migrate_WhenLegacyFenceListIsEmpty_AddsDefaultFence()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 8;
        config.Fences.Clear();

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Single(config.Fences);
    }
}
