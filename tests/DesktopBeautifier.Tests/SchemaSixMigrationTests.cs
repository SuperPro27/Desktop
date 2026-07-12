using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SchemaSixMigrationTests
{
    [Fact]
    public void VersionFiveMigration_PreservesFirstMembershipAndAssignsStableManualOrder()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 5;
        config.Fences[0].Items.Add(new FenceItemConfig { ShellIdentity = @"C:\Desktop\a.txt" });
        config.Fences[0].Items.Add(new FenceItemConfig { ShellIdentity = @"C:\Desktop\b.txt" });
        config.Fences.Add(new FenceConfig
        {
            Id = "other",
            Items = [new FenceItemConfig { ShellIdentity = @"C:\Desktop\a.txt" }]
        });

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(8, config.Version);
        Assert.Equal([0, 1], config.Fences[0].Items.Select(item => item.ManualOrder));
        Assert.Empty(config.Fences[1].Items);
        Assert.Equal("native-layout", config.NativeFenceEnhancementMode);
    }
}
