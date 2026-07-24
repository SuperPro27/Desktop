namespace DesktopBeautifier.Services;

public static class FenceScrollBarPolicy
{
    public const double DefaultOverflowTolerance = 4;
    private const double ItemHorizontalMargin = 8;
    private const double ItemVerticalMargin = 8;
    private const double ItemPadding = 8;
    private const double MaximumLabelHeight = 32;
    private const double LabelTopMargin = 5;

    public static bool ShouldShowVerticalScrollBar(
        int itemCount,
        double contentWidth,
        double contentHeight,
        double itemWidth,
        double itemMinHeight,
        double iconPixels,
        bool showLabels,
        string? viewMode,
        double overflowTolerance = DefaultOverflowTolerance)
    {
        if (itemCount <= 0 ||
            !IsPositiveFinite(contentWidth) ||
            !IsPositiveFinite(contentHeight) ||
            !IsPositiveFinite(itemWidth) ||
            !IsPositiveFinite(itemMinHeight) ||
            !IsPositiveFinite(iconPixels))
        {
            return false;
        }

        var cellWidth = itemWidth + ItemHorizontalMargin;
        var columns = Math.Max(1, (int)Math.Floor((contentWidth + 0.1) / cellWidth));
        var rows = (itemCount + columns - 1) / columns;
        var labelHeight = showLabels ? MaximumLabelHeight : 0;
        var visualContentHeight = string.Equals(viewMode, "wide-card", StringComparison.Ordinal)
            ? Math.Max(iconPixels, labelHeight) + ItemPadding
            : iconPixels +
                (showLabels ? LabelTopMargin + labelHeight : 0) +
                ItemPadding;
        var rowHeight = Math.Max(itemMinHeight, visualContentHeight) + ItemVerticalMargin;
        var lastRowVisibleHeight = Math.Min(
            rowHeight,
            visualContentHeight + ItemVerticalMargin);
        var requiredHeight = ((rows - 1) * rowHeight) + lastRowVisibleHeight;
        return requiredHeight - contentHeight > Math.Max(0, overflowTolerance);
    }

    private static bool IsPositiveFinite(double value)
    {
        return double.IsFinite(value) && value > 0;
    }
}
