using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class StartupLaunchServiceTests
{
    [Fact]
    public void SetEnabled_WritesQuotedExecutablePathWhenEnabled()
    {
        var store = new InMemoryStartupLaunchStore();
        var service = new StartupLaunchService(store, "C:\\Program Files\\Desktop Beautifier\\DesktopBeautifier.exe");

        service.SetEnabled(true);

        Assert.True(store.Values.TryGetValue(StartupLaunchService.RunValueName, out var value));
        Assert.Equal("\"C:\\Program Files\\Desktop Beautifier\\DesktopBeautifier.exe\"", value);
    }

    [Fact]
    public void SetEnabled_RemovesRunValueWhenDisabled()
    {
        var store = new InMemoryStartupLaunchStore
        {
            Values =
            {
                [StartupLaunchService.RunValueName] = "\"C:\\App\\DesktopBeautifier.exe\""
            }
        };
        var service = new StartupLaunchService(store, "C:\\App\\DesktopBeautifier.exe");

        service.SetEnabled(false);

        Assert.False(store.Values.ContainsKey(StartupLaunchService.RunValueName));
    }

    [Fact]
    public void IsEnabled_ReturnsTrueOnlyForCurrentExecutable()
    {
        var store = new InMemoryStartupLaunchStore
        {
            Values =
            {
                [StartupLaunchService.RunValueName] = "\"C:\\App\\DesktopBeautifier.exe\""
            }
        };

        Assert.True(new StartupLaunchService(store, "C:\\App\\DesktopBeautifier.exe").IsEnabled());
        Assert.False(new StartupLaunchService(store, "D:\\Other\\DesktopBeautifier.exe").IsEnabled());
    }

    private sealed class InMemoryStartupLaunchStore : IStartupLaunchStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string? GetValue(string name)
        {
            return Values.GetValueOrDefault(name);
        }

        public void SetValue(string name, string value)
        {
            Values[name] = value;
        }

        public void DeleteValue(string name)
        {
            Values.Remove(name);
        }
    }
}
