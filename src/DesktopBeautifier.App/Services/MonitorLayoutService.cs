using DesktopBeautifier.Models;
using Forms = System.Windows.Forms;

namespace DesktopBeautifier.Services;

public sealed record MonitorWorkArea(
    string MonitorId,
    bool IsPrimary,
    double X,
    double Y,
    double Width,
    double Height,
    double DpiScale = 1)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

public sealed record DesktopLayout(
    string PrimaryMonitorId,
    IReadOnlyList<MonitorWorkArea> WorkAreas,
    FenceBounds VirtualBounds)
{
    public MonitorWorkArea? FindWorkArea(string monitorId)
    {
        return WorkAreas.FirstOrDefault(area =>
            string.Equals(area.MonitorId, monitorId, StringComparison.OrdinalIgnoreCase));
    }

    public MonitorWorkArea FindPrimaryWorkArea()
    {
        return WorkAreas.FirstOrDefault(area =>
                string.Equals(area.MonitorId, PrimaryMonitorId, StringComparison.OrdinalIgnoreCase)) ??
            WorkAreas.First();
    }
}

public sealed class MonitorLayoutService
{
    private const double DefaultFenceX = 80;
    private const double DefaultFenceY = 80;
    private const double DefaultFenceWidth = 360;
    private const double DefaultFenceHeight = 240;

    public DesktopLayout GetCurrentLayout()
    {
        return CreateLayout(Forms.Screen.AllScreens.Select((screen, index) =>
        {
            var workArea = screen.WorkingArea;
            var monitorId = string.IsNullOrWhiteSpace(screen.DeviceName)
                ? $"monitor-{index + 1}"
                : screen.DeviceName;
            return new MonitorWorkArea(
                monitorId,
                screen.Primary,
                workArea.Left,
                workArea.Top,
                workArea.Width,
                workArea.Height,
                1);
        }));
    }

    public static DesktopLayout CreateLayout(IEnumerable<MonitorWorkArea> workAreas)
    {
        var areas = workAreas
            .Where(area => area.Width > 0 && area.Height > 0)
            .ToList();
        if (areas.Count == 0)
        {
            areas.Add(new MonitorWorkArea("primary", true, 0, 0, 1, 1, 1));
        }

        var primary = areas.FirstOrDefault(area => area.IsPrimary) ?? areas[0];
        var left = areas.Min(area => area.X);
        var top = areas.Min(area => area.Y);
        var right = areas.Max(area => area.Right);
        var bottom = areas.Max(area => area.Bottom);

        return new DesktopLayout(
            primary.MonitorId,
            areas,
            new FenceBounds(left, top, right - left, bottom - top));
    }

    public static DesktopLayout ScaleLayout(DesktopLayout layout, double scaleX, double scaleY)
    {
        if (!IsValidPositive(scaleX))
        {
            scaleX = 1;
        }

        if (!IsValidPositive(scaleY))
        {
            scaleY = 1;
        }

        return CreateLayout(layout.WorkAreas.Select(area => new MonitorWorkArea(
            area.MonitorId,
            area.IsPrimary,
            area.X * scaleX,
            area.Y * scaleY,
            area.Width * scaleX,
            area.Height * scaleY,
            area.DpiScale)));
    }

    public static MonitorWorkArea? FindWorkArea(string monitorId, DesktopLayout layout)
    {
        return layout.FindWorkArea(monitorId);
    }

    public static MonitorWorkArea FindPrimaryWorkArea(DesktopLayout layout)
    {
        return layout.FindPrimaryWorkArea();
    }

    public static FenceBounds ToCanvasBounds(FenceConfig fence, DesktopLayout layout)
    {
        var monitor = layout.FindWorkArea(fence.MonitorId) ?? layout.FindPrimaryWorkArea();
        var repaired = RepairFenceBounds(fence, monitor);
        var clamped = FenceBoundary.Clamp(
            repaired.X,
            repaired.Y,
            repaired.Width,
            repaired.Height,
            monitor.Width,
            monitor.Height);
        return new FenceBounds(
            monitor.X - layout.VirtualBounds.X + clamped.X,
            monitor.Y - layout.VirtualBounds.Y + clamped.Y,
            clamped.Width,
            clamped.Height);
    }

    public static void SaveCanvasBounds(FenceConfig fence, FenceBounds canvasBounds, DesktopLayout layout)
    {
        var absoluteBounds = new FenceBounds(
            layout.VirtualBounds.X + canvasBounds.X,
            layout.VirtualBounds.Y + canvasBounds.Y,
            canvasBounds.Width,
            canvasBounds.Height);
        var monitor = SelectMonitorForBounds(absoluteBounds, layout);
        var relativeBounds = FenceBoundary.Clamp(
            absoluteBounds.X - monitor.X,
            absoluteBounds.Y - monitor.Y,
            absoluteBounds.Width,
            absoluteBounds.Height,
            monitor.Width,
            monitor.Height);

        fence.MonitorId = monitor.MonitorId;
        fence.X = relativeBounds.X;
        fence.Y = relativeBounds.Y;
        fence.Width = relativeBounds.Width;
        fence.Height = relativeBounds.Height;
    }

    public static void CopyToConfig(DesktopLayout layout, MonitorLayoutConfig config)
    {
        config.PrimaryMonitorId = layout.PrimaryMonitorId;
        config.WorkAreas.Clear();
        foreach (var area in layout.WorkAreas)
        {
            config.WorkAreas.Add(new MonitorWorkAreaConfig
            {
                MonitorId = area.MonitorId,
                X = area.X,
                Y = area.Y,
                Width = area.Width,
                Height = area.Height,
                DpiScale = area.DpiScale
            });
        }
    }

    private static MonitorWorkArea SelectMonitorForBounds(FenceBounds bounds, DesktopLayout layout)
    {
        var monitor = layout.WorkAreas
            .Select(area => new { Area = area, Intersection = GetIntersectionArea(bounds, area) })
            .OrderByDescending(item => item.Intersection)
            .FirstOrDefault(item => item.Intersection > 0)
            ?.Area;
        if (monitor is not null)
        {
            return monitor;
        }

        var centerX = bounds.X + bounds.Width / 2;
        var centerY = bounds.Y + bounds.Height / 2;
        return layout.WorkAreas.FirstOrDefault(area =>
                centerX >= area.X &&
                centerX <= area.Right &&
                centerY >= area.Y &&
                centerY <= area.Bottom) ??
            layout.FindPrimaryWorkArea();
    }

    private static double GetIntersectionArea(FenceBounds bounds, MonitorWorkArea area)
    {
        var left = Math.Max(bounds.X, area.X);
        var top = Math.Max(bounds.Y, area.Y);
        var right = Math.Min(bounds.X + bounds.Width, area.Right);
        var bottom = Math.Min(bounds.Y + bounds.Height, area.Bottom);
        return Math.Max(0, right - left) * Math.Max(0, bottom - top);
    }

    private static FenceBounds RepairFenceBounds(FenceConfig fence, MonitorWorkArea monitor)
    {
        var widthFallback = Math.Min(DefaultFenceWidth, Math.Max(1, monitor.Width));
        var heightFallback = Math.Min(DefaultFenceHeight, Math.Max(1, monitor.Height));
        var width = IsValidPositive(fence.Width) ? fence.Width : widthFallback;
        var height = IsValidPositive(fence.Height) ? fence.Height : heightFallback;
        var x = IsFinite(fence.X) ? fence.X : DefaultFenceX;
        var y = IsFinite(fence.Y) ? fence.Y : DefaultFenceY;

        return new FenceBounds(x, y, width, height);
    }

    private static bool IsValidPositive(double value)
    {
        return IsFinite(value) && value > 0;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
