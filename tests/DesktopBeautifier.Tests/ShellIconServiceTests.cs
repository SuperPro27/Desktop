using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellIconServiceTests
{
    [Fact]
    public void TryExtractIcon_WhenPathExists_ReturnsIcon()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "icon test");
        var service = new ShellIconService();

        using var icon = service.TryExtractIcon(path);

        Assert.NotNull(icon);
    }
}
