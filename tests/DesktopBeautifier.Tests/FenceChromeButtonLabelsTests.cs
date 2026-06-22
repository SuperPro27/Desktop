using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceChromeButtonLabelsTests
{
    [Fact]
    public void Close_ReturnsCloseGlyph()
    {
        Assert.Equal("\u00d7", FenceChromeButtonLabels.Close);
    }
}
