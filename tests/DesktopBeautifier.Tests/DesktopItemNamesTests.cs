using DesktopBeautifier.Models;

namespace DesktopBeautifier.Tests;

public sealed class DesktopItemNamesTests
{
    [Theory]
    [InlineData("C:/Users/name/Desktop/Fork.lnk", "Fork")]
    [InlineData("C:/Users/name/Desktop/Age of Wonders 4.url", "Age of Wonders 4")]
    [InlineData("C:/Users/name/Desktop/readme.txt", "readme.txt")]
    public void FromPath_HidesShortcutSuffixes(string path, string expected)
    {
        Assert.Equal(expected, DesktopItemNames.FromPath(path));
    }
}
