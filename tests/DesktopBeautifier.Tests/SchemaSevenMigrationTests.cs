using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SchemaSevenMigrationTests
{
    [Fact]
    public void Migrate_FromVersionSix_EnablesLooseDesktopAutoArrange()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 6;
        config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons = false;

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(8, config.Version);
        Assert.True(config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons);
    }
}
