using System.Globalization;
using System.Windows;
using DesktopBeautifier.Converters;

namespace DesktopBeautifier.Tests;

public sealed class CoverButtonVisibilityConverterTests
{
    [Theory]
    [InlineData("cover-card", true, false)]
    [InlineData("cover-card", false, true)]
    [InlineData("wide-card", true, false)]
    [InlineData("wide-card", false, true)]
    public void Convert_CardModeAndActive_ReturnsVisible(string viewMode, bool isMouseOver, bool isSelected)
    {
        var converter = new CoverButtonVisibilityConverter();

        var result = converter.Convert([viewMode, isMouseOver, isSelected], typeof(Visibility), new object(), CultureInfo.InvariantCulture);

        Assert.Equal(Visibility.Visible, result);
    }

    [Theory]
    [InlineData("grid", true, true)]
    [InlineData("compact", true, true)]
    [InlineData("cover-card", false, false)]
    [InlineData("wide-card", false, false)]
    public void Convert_NonCardModeOrInactive_ReturnsCollapsed(string viewMode, bool isMouseOver, bool isSelected)
    {
        var converter = new CoverButtonVisibilityConverter();

        var result = converter.Convert([viewMode, isMouseOver, isSelected], typeof(Visibility), new object(), CultureInfo.InvariantCulture);

        Assert.Equal(Visibility.Collapsed, result);
    }
}
