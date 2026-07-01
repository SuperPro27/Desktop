namespace DesktopBeautifier.Services;

public static class ScreenPlacementService
{
    public static FenceMenuPlacement CenterInPrimary(double popupWidth, double popupHeight, DesktopLayout layout)
    {
        var primaryBounds = GetPrimaryCanvasBounds(layout);
        return CenterInBounds(popupWidth, popupHeight, primaryBounds);
    }

    public static FenceMenuPlacement ClampPopupToMonitor(
        double requestedX,
        double requestedY,
        double popupWidth,
        double popupHeight,
        DesktopLayout layout)
    {
        var monitorBounds = GetMonitorCanvasBoundsForPoint(requestedX, requestedY, layout);
        return FenceMenuPlacement.Clamp(requestedX, requestedY, popupWidth, popupHeight, monitorBounds);
    }

    public static FenceMenuPlacement GetSubMenuPlacement(
        double mainMenuX,
        double mainMenuY,
        double mainMenuWidth,
        double subMenuWidth,
        double subMenuHeight,
        double topOffset,
        DesktopLayout layout)
    {
        var monitorBounds = GetMonitorCanvasBoundsForPoint(mainMenuX, mainMenuY, layout);
        var desiredX = mainMenuX + mainMenuWidth;
        if (desiredX + subMenuWidth + FenceMenuPlacement.Margin > monitorBounds.X + monitorBounds.Width)
        {
            desiredX = mainMenuX - subMenuWidth;
        }

        return FenceMenuPlacement.Clamp(
            desiredX,
            mainMenuY + topOffset,
            subMenuWidth,
            subMenuHeight,
            monitorBounds);
    }

    public static FenceBounds GetPrimaryCanvasBounds(DesktopLayout layout)
    {
        return ToCanvasBounds(layout.FindPrimaryWorkArea(), layout);
    }

    public static FenceBounds GetMonitorCanvasBoundsForPoint(double x, double y, DesktopLayout layout)
    {
        return layout.WorkAreas
            .Select(area => ToCanvasBounds(area, layout))
            .FirstOrDefault(bounds => Contains(bounds, x, y), GetPrimaryCanvasBounds(layout));
    }

    private static FenceMenuPlacement CenterInBounds(double popupWidth, double popupHeight, FenceBounds bounds)
    {
        var requestedX = bounds.X + (bounds.Width - popupWidth) / 2;
        var requestedY = bounds.Y + (bounds.Height - popupHeight) / 2;
        return FenceMenuPlacement.Clamp(requestedX, requestedY, popupWidth, popupHeight, bounds);
    }

    private static FenceBounds ToCanvasBounds(MonitorWorkArea monitor, DesktopLayout layout)
    {
        return new FenceBounds(
            monitor.X - layout.VirtualBounds.X,
            monitor.Y - layout.VirtualBounds.Y,
            monitor.Width,
            monitor.Height);
    }

    private static bool Contains(FenceBounds bounds, double x, double y)
    {
        return x >= bounds.X &&
            x <= bounds.X + bounds.Width &&
            y >= bounds.Y &&
            y <= bounds.Y + bounds.Height;
    }
}
