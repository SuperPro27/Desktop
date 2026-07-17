using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SchemaNineMigrationTests
{
    [Fact]
    public void VersionEightMigration_EnablesShellProxyAndPreservesMembers()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 8;
        config.NativeFenceEnhancementMode = "native-layout";
        var member = new FenceItemConfig
        {
            ShellIdentity = @"C:\Desktop\one.txt",
            Path = @"C:\Desktop\one.txt",
            ManualOrder = 3
        };
        config.Fences[0].Items.Add(member);

        Assert.True(AppConfigMigrator.Migrate(config));
        Assert.Equal(9, config.Version);
        Assert.Equal("shell-proxy", config.NativeFenceEnhancementMode);
        Assert.Same(member, Assert.Single(config.Fences[0].Items));
        Assert.Equal(3, member.ManualOrder);
        Assert.Equal(@"C:\Desktop\one.txt", member.Path);
    }
}
