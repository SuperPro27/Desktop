using System.Globalization;
using DesktopBeautifier.Converters;

namespace DesktopBeautifier.Tests;

public sealed class InsertionTargetConverterTests
{
    [Fact]
    public void Convert_ReturnsTrueWhenItemIdMatchesInsertionTarget()
    {
        var converter = new InsertionTargetConverter();

        var result = converter.Convert(
            ["item-b", "item-b"],
            typeof(bool),
            string.Empty,
            CultureInfo.InvariantCulture);

        Assert.True((bool)result);
    }

    [Fact]
    public void Convert_ReturnsFalseWhenValuesDoNotMatch()
    {
        var converter = new InsertionTargetConverter();

        var result = converter.Convert(
            ["item-a", "item-b"],
            typeof(bool),
            string.Empty,
            CultureInfo.InvariantCulture);

        Assert.False((bool)result);
    }
}
