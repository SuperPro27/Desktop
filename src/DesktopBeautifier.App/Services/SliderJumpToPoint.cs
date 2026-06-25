namespace DesktopBeautifier.Services;

public static class SliderJumpToPoint
{
    public static double CalculateValue(
        double minimum,
        double maximum,
        double actualWidth,
        double clickX)
    {
        if (actualWidth <= 0 || maximum <= minimum)
        {
            return minimum;
        }

        var ratio = Math.Clamp(clickX / actualWidth, 0, 1);
        return minimum + (maximum - minimum) * ratio;
    }
}
