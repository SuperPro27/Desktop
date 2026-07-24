using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class NativeDesktopLayoutMapper
{
    public static bool TryMapToDesktopLayout(
        NativeDesktopItemPlacement placement,
        NativeDesktopLayoutSnapshot snapshot,
        DesktopLayout desktopLayout,
        out DesktopItemLayoutConfig mapped)
    {
        mapped = new DesktopItemLayoutConfig();
        if (desktopLayout.WorkAreas.Count == 0)
        {
            return false;
        }

        var centerX = placement.ScreenX + snapshot.CellWidthPixels / 2d;
        var centerY = placement.ScreenY + snapshot.CellHeightPixels / 2d;
        var monitor = FindMonitor(centerX, centerY, desktopLayout);
        var dpiScale = Math.Max(monitor.DpiScale, 0.01);
        mapped = new DesktopItemLayoutConfig
        {
            Path = placement.Identity.FileSystemPath ?? placement.Identity.ParsingName,
            ShellIdentity = placement.Identity.Clone(),
            MonitorId = monitor.MonitorId,
            X = (placement.ScreenX - monitor.X) / dpiScale,
            Y = (placement.ScreenY - monitor.Y) / dpiScale,
            Width = Math.Max(16, snapshot.CellWidthPixels / dpiScale - 8),
            Height = Math.Max(16, snapshot.CellHeightPixels / dpiScale - 12),
            PositionResolved = true
        };
        return IsFinite(mapped.X) && IsFinite(mapped.Y);
    }

    public static NativeDesktopWritePosition MapToNativePosition(
        DesktopItemLayoutConfig itemLayout,
        DesktopLayout desktopLayout)
    {
        var monitor = desktopLayout.FindWorkArea(itemLayout.MonitorId) ??
            desktopLayout.FindPrimaryWorkArea();
        var dpiScale = Math.Max(monitor.DpiScale, 0.01);
        return new NativeDesktopWritePosition(
            itemLayout.ShellIdentity.Clone(),
            monitor.X + itemLayout.X * dpiScale,
            monitor.Y + itemLayout.Y * dpiScale);
    }

    private static MonitorWorkArea FindMonitor(double screenX, double screenY, DesktopLayout layout)
    {
        var containing = layout.WorkAreas.FirstOrDefault(monitor =>
            screenX >= monitor.X &&
            screenX < monitor.Right &&
            screenY >= monitor.Y &&
            screenY < monitor.Bottom);
        if (containing is not null)
        {
            return containing;
        }

        return layout.WorkAreas
            .OrderBy(monitor => DistanceSquaredToBounds(screenX, screenY, monitor))
            .FirstOrDefault() ??
            layout.FindPrimaryWorkArea();
    }

    private static double DistanceSquaredToBounds(
        double x,
        double y,
        MonitorWorkArea monitor)
    {
        var dx = x < monitor.X
            ? monitor.X - x
            : x > monitor.Right
                ? x - monitor.Right
                : 0;
        var dy = y < monitor.Y
            ? monitor.Y - y
            : y > monitor.Bottom
                ? y - monitor.Bottom
                : 0;
        return dx * dx + dy * dy;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
