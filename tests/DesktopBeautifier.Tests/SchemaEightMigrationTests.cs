using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SchemaEightMigrationTests
{
    [Fact]
    public void Migrate_FromVersionSeven_MarksMonitorIdentityForRuntimeMigration()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 7;
        config.MonitorLayout.IdentityVersion = 1;

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(8, config.Version);
        Assert.Equal(0, config.MonitorLayout.IdentityVersion);
    }
}
