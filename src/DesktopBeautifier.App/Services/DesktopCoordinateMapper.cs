namespace DesktopBeautifier.Services;

public static class DesktopCoordinateMapper
{
    public static FenceBounds GetMonitorCanvasBounds(MonitorWorkArea monitor, DesktopLayout layout)
    {
        return new FenceBounds(
            (monitor.X - layout.PhysicalVirtualBounds.X) / layout.RootDpiScale,
            (monitor.Y - layout.PhysicalVirtualBounds.Y) / layout.RootDpiScale,
            monitor.Width / layout.RootDpiScale,
            monitor.Height / layout.RootDpiScale);
    }

    public static FenceBounds MonitorLocalDipToCanvas(
        FenceBounds localBounds,
        MonitorWorkArea monitor,
        DesktopLayout layout)
    {
        var monitorBounds = GetMonitorCanvasBounds(monitor, layout);
        var scale = monitor.DpiScale / layout.RootDpiScale;
        return new FenceBounds(
            monitorBounds.X + localBounds.X * scale,
            monitorBounds.Y + localBounds.Y * scale,
            localBounds.Width * scale,
            localBounds.Height * scale);
    }

    public static FenceBounds CanvasToMonitorLocalDip(
        FenceBounds canvasBounds,
        MonitorWorkArea monitor,
        DesktopLayout layout)
    {
        var monitorBounds = GetMonitorCanvasBounds(monitor, layout);
        var scale = layout.RootDpiScale / monitor.DpiScale;
        return new FenceBounds(
            (canvasBounds.X - monitorBounds.X) * scale,
            (canvasBounds.Y - monitorBounds.Y) * scale,
            canvasBounds.Width * scale,
            canvasBounds.Height * scale);
    }

    public static System.Windows.Point ScreenPixelsToCanvas(
        double screenX,
        double screenY,
        DesktopLayout layout)
    {
        return new System.Windows.Point(
            (screenX - layout.PhysicalVirtualBounds.X) / layout.RootDpiScale,
            (screenY - layout.PhysicalVirtualBounds.Y) / layout.RootDpiScale);
    }

    public static System.Windows.Point CanvasToScreenPixels(
        double canvasX,
        double canvasY,
        DesktopLayout layout)
    {
        return new System.Windows.Point(
            layout.PhysicalVirtualBounds.X + canvasX * layout.RootDpiScale,
            layout.PhysicalVirtualBounds.Y + canvasY * layout.RootDpiScale);
    }
}
