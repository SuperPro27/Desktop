using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SchemaSevenMigrationTests
{
    [Fact]
    public void VersionSixMigration_EnablesSafeDesktopFenceTapVisibility()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 6;
        config.NativeFenceEnhancementMode = "off";

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(8, config.Version);
        Assert.Equal("native-layout", config.NativeFenceEnhancementMode);
    }
}
