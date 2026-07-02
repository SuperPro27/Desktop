using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class AppConfigMigratorTests
{
    [Fact]
    public void Migrate_WhenVersionOne_EnablesDesktopTakeoverDefaultsAndClearsLegacyDefaultItems()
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
        Assert.True(config.HideNativeDesktopIcons);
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
    public void Migrate_WhenFenceListIsEmpty_AddsDefaultFence()
    {
        var config = AppConfig.CreateDefault();
        config.Fences.Clear();

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        var fence = Assert.Single(config.Fences);
        Assert.Equal("default", fence.Id);
        Assert.Equal("默认分区", fence.Title);
    }
}
