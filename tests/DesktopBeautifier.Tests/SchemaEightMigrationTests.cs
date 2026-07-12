using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SchemaEightMigrationTests
{
    [Fact]
    public void VersionSevenMigration_EnablesNativeExplorerLayoutWithoutChangingMembership()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 7;
        config.NativeFenceEnhancementMode = "on";
        var member = new FenceItemConfig { ShellIdentity = @"C:\Desktop\one.txt", ManualOrder = 4 };
        config.Fences[0].Items.Add(member);

        Assert.True(AppConfigMigrator.Migrate(config));
        Assert.Equal(8, config.Version);
        Assert.Equal("native-layout", config.NativeFenceEnhancementMode);
        Assert.Same(member, Assert.Single(config.Fences[0].Items));
        Assert.Equal(4, member.ManualOrder);
    }
}
