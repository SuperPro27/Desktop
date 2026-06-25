using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SliderJumpToPointTests
{
    [Fact]
    public void CalculateValue_MapsHorizontalClickToSliderRange()
    {
        var value = SliderJumpToPoint.CalculateValue(
            minimum: 34,
            maximum: 86,
            actualWidth: 200,
            clickX: 100);

        Assert.Equal(60, value);
    }

    [Theory]
    [InlineData(-20, 34)]
    [InlineData(240, 86)]
    public void CalculateValue_ClampsClickOutsideTrack(double clickX, double expected)
    {
        var value = SliderJumpToPoint.CalculateValue(
            minimum: 34,
            maximum: 86,
            actualWidth: 200,
            clickX: clickX);

        Assert.Equal(expected, value);
    }
}
