using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ConfigStoreTests
{
    [Fact]
    public async Task LoadAsync_WhenFileMissing_CreatesDefaultConfig()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new ConfigStore(Path.Combine(directory, "config.json"));

        var config = await store.LoadAsync();

        Assert.Equal(8, config.Version);
        Assert.False(config.HideNativeDesktopIcons);
        Assert.False(config.StartWithWindows);
        Assert.False(config.EnableDiagnostics);
        Assert.Single(config.Fences);
        Assert.Equal("默认分区", config.Fences[0].Title);
        Assert.True(File.Exists(Path.Combine(directory, "config.json")));
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RestoresFenceLayout()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        var store = new ConfigStore(path);
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 128;
        config.Fences[0].Y = 96;
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Id = "item-1",
            Kind = "file",
            Path = "C:/Temp/readme.txt",
            DisplayName = "readme.txt"
        });

        await store.SaveAsync(config);
        var restored = await store.LoadAsync();

        Assert.Equal(128, restored.Fences[0].X);
        Assert.Equal(96, restored.Fences[0].Y);
        Assert.Equal("readme.txt", restored.Fences[0].Items[0].DisplayName);
    }

    [Fact]
    public async Task SaveAsync_DoesNotPersistTransientSelection()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        var store = new ConfigStore(path);
        var config = AppConfig.CreateDefault();
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Id = "item-1",
            Kind = "file",
            Path = "C:/Temp/readme.txt",
            DisplayName = "readme.txt",
            IsSelected = true
        });

        await store.SaveAsync(config);
        var json = await File.ReadAllTextAsync(path);
        var restored = await store.LoadAsync();

        Assert.DoesNotContain("isSelected", json);
        Assert.False(restored.Fences[0].Items[0].IsSelected);
    }

    [Fact]
    public async Task LoadAsync_WhenThemeFieldsMissing_UsesThemeDefaults()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(path, """
        {
          "version": 2,
          "theme": {},
          "hideNativeDesktopIcons": true,
          "startWithWindows": false,
          "fences": []
        }
        """);
        var store = new ConfigStore(path);

        var config = await store.LoadAsync();

        Assert.Equal(0.58, config.Theme.Opacity);
        Assert.Equal(0.28, config.Theme.BorderOpacity);
        Assert.Equal(0.22, config.Theme.HeaderOpacity);
        Assert.True(config.Theme.DefaultShowLabels);
    }

    [Fact]
    public async Task LoadAsync_WhenLongTermFieldsMissing_UsesModuleDefaults()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(path, """
        {
          "version": 2,
          "theme": {},
          "hideNativeDesktopIcons": true,
          "startWithWindows": false,
          "fences": []
        }
        """);
        var store = new ConfigStore(path);

        var config = await store.LoadAsync();

        Assert.NotNull(config.MonitorLayout);
        Assert.NotNull(config.SystemEffects);
        Assert.False(config.SystemEffects.Enabled);
        Assert.Equal("acrylic-lite", config.SystemEffects.TaskbarMode);
        Assert.Equal("auto", config.SystemEffects.TaskbarTintPreset);
        Assert.True(config.SystemEffects.DefaultAppearance.ShowLine);
        Assert.NotNull(config.Widgets);
        Assert.Empty(config.Widgets);
    }

    [Fact]
    public async Task LoadAsync_WhenConfigVersionIsOld_MigratesAndPersistsCurrentVersion()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(path, """
        {
          "version": 2,
          "theme": {},
          "hideNativeDesktopIcons": false,
          "startWithWindows": false,
          "fences": [
            {
              "id": "default",
              "title": "旧分区",
              "items": [
                {
                  "id": "item-1",
                  "kind": "file",
                  "path": "C:/Temp/readme.txt",
                  "displayName": "readme.txt"
                }
              ]
            }
          ]
        }
        """);
        var store = new ConfigStore(path);

        var config = await store.LoadAsync();
        var persisted = await File.ReadAllTextAsync(path);

        Assert.Equal(AppConfigMigrator.CurrentVersion, config.Version);
        Assert.Contains("\"version\": 8", persisted);
        Assert.False(config.HideNativeDesktopIcons);
        Assert.Single(config.Fences[0].Items);
    }

    [Fact]
    public async Task LoadAsync_WhenConfigIsCorrupt_RestoresLastValidBackup()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        var store = new ConfigStore(path);
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 321;
        config.Fences[0].Y = 123;

        await store.SaveAsync(config);
        await File.WriteAllTextAsync(path, "{ broken json");

        var restored = await store.LoadAsync();

        Assert.Equal(321, restored.Fences[0].X);
        Assert.Equal(123, restored.Fences[0].Y);
    }

    [Fact]
    public async Task SaveAsync_WhenTempWriteFails_LeavesExistingConfigReadable()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        var store = new ConfigStore(path);
        var original = AppConfig.CreateDefault();
        original.Fences[0].X = 111;
        var replacement = AppConfig.CreateDefault();
        replacement.Fences[0].X = 999;

        await store.SaveAsync(original);
        Directory.CreateDirectory(path + ".tmp");

        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveAsync(replacement));
        Directory.Delete(path + ".tmp");
        var restored = await store.LoadAsync();

        Assert.Equal(111, restored.Fences[0].X);
    }
}
