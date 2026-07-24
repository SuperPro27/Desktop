using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellItemIdentityTests
{
    [Fact]
    public void Ensure_BackfillsLegacyPath()
    {
        var item = new FenceItemConfig { Path = @"C:\Temp\alpha.txt" };

        var identity = ShellItemIdentityComparer.Ensure(item);

        Assert.Equal(item.Path, identity.ParsingName);
        Assert.Equal(item.Path, identity.FileSystemPath);
    }

    [Fact]
    public void Equals_UsesParsingNameBeforeFileSystemPath()
    {
        var left = new ShellItemIdentity
        {
            ParsingName = @"C:\Temp\Alpha.txt",
            FileSystemPath = @"C:\Temp\old.txt"
        };
        var right = new ShellItemIdentity
        {
            ParsingName = @"c:\temp\alpha.txt",
            FileSystemPath = @"C:\Temp\new.txt"
        };

        Assert.True(ShellItemIdentityComparer.Equals(left, right));
    }
}
