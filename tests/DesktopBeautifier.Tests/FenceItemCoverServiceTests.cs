using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceItemCoverServiceTests
{
    [Theory]
    [InlineData(".png")]
    [InlineData(".jpg")]
    [InlineData(".jpeg")]
    [InlineData(".bmp")]
    [InlineData(".ico")]
    public void IsSupportedCoverPath_AcceptsSupportedImageExtensions(string extension)
    {
        Assert.True(FenceItemCoverService.IsSupportedCoverPath("C:/covers/image" + extension));
    }

    [Theory]
    [InlineData("")]
    [InlineData("C:/covers/image.gif")]
    [InlineData("C:/covers/image.txt")]
    [InlineData("C:/covers/image")]
    public void IsSupportedCoverPath_RejectsUnsupportedPaths(string path)
    {
        Assert.False(FenceItemCoverService.IsSupportedCoverPath(path));
    }

    [Fact]
    public void CanUseCoverPath_RequiresSupportedExistingFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, [1, 2, 3]);

        try
        {
            Assert.True(FenceItemCoverService.CanUseCoverPath(path));
            Assert.False(FenceItemCoverService.CanUseCoverPath(path + ".missing"));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
