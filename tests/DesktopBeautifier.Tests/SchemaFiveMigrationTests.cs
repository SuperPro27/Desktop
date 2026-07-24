using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SchemaFiveMigrationTests
{
    [Fact]
    public async Task ConfigStore_MigrationPreservesVersionFourFileAsBackup()
    {
        var root = Path.Combine(Path.GetTempPath(), "DesktopBeautifier.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "config.json");
        await File.WriteAllTextAsync(
            path,
            """
            {
              "version": 4,
              "hideNativeDesktopIcons": true,
              "fences": [
                {
                  "id": "default",
                  "title": "默认分区",
                  "items": [
                    {
                      "id": "item-1",
                      "path": "C:/Temp/readme.txt",
                      "displayName": "readme.txt"
                    }
                  ]
                }
              ]
            }
            """);

        try
        {
            var store = new ConfigStore(path);

            var config = await store.LoadAsync();
            var backup = await File.ReadAllTextAsync(path + ".bak");

            Assert.Equal(8, config.Version);
            Assert.Contains("\"version\": 4", backup);
            Assert.Equal(
                "C:/Temp/readme.txt",
                config.Fences[0].Items[0].ShellIdentity.ParsingName);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void Migrate_BackfillsFenceAndDesktopLayoutShellIdentities()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 4;
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Path = @"C:\Users\name\Desktop\readme.txt",
            DisplayName = "readme.txt"
        });
        config.DesktopItemLayouts.Add(new DesktopItemLayoutConfig
        {
            Path = @"C:\Users\name\Desktop\folder"
        });

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(8, config.Version);
        Assert.Equal(
            @"C:\Users\name\Desktop\readme.txt",
            config.Fences[0].Items[0].ShellIdentity.ParsingName);
        Assert.Equal(
            @"C:\Users\name\Desktop\folder",
            config.DesktopItemLayouts[0].ShellIdentity.ParsingName);
    }

    [Fact]
    public void Migrate_PreservesExistingParsingIdentity()
    {
        var config = AppConfig.CreateDefault();
        config.Version = 4;
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Path = @"C:\Users\name\Desktop\shortcut.lnk",
            ShellIdentity = new ShellItemIdentity
            {
                ParsingName = "shell:custom-item",
                FileSystemPath = @"C:\Users\name\Desktop\shortcut.lnk"
            }
        });

        AppConfigMigrator.Migrate(config);

        Assert.Equal("shell:custom-item", config.Fences[0].Items[0].ShellIdentity.ParsingName);
    }
}
