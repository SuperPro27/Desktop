using DesktopBeautifier.Models;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace DesktopBeautifier.Services;

public sealed record MonitorWorkArea(
    string MonitorId,
    bool IsPrimary,
    double X,
    double Y,
    double Width,
    double Height,
    double DpiScale = 1,
    string RuntimeDeviceName = "",
    string IdentitySource = "configured")
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double DipWidth => Width / Math.Max(DpiScale, 0.01);
    public double DipHeight => Height / Math.Max(DpiScale, 0.01);
}

public sealed record DesktopLayout(
    string PrimaryMonitorId,
    IReadOnlyList<MonitorWorkArea> WorkAreas,
    FenceBounds VirtualBounds,
    FenceBounds PhysicalVirtualBounds,
    double RootDpiScale)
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

public interface IMonitorTopologyProvider
{
    DesktopLayout GetSnapshot();
}

public sealed class MonitorLayoutService : IMonitorTopologyProvider
{
    private const double DefaultFenceX = 80;
    private const double DefaultFenceY = 80;
    private const double DefaultFenceWidth = 360;
    private const double DefaultFenceHeight = 240;
    private readonly IMonitorIdentityProvider _identityProvider;

    public MonitorLayoutService(IMonitorIdentityProvider? identityProvider = null)
    {
        _identityProvider = identityProvider ?? new MonitorIdentityService();
    }

    public DesktopLayout GetCurrentLayout()
    {
        return GetSnapshot();
    }

    public DesktopLayout GetSnapshot()
    {
        var identities = _identityProvider.GetActiveIdentities();
        return CreateLayout(Forms.Screen.AllScreens.Select((screen, index) =>
        {
            var workArea = screen.WorkingArea;
            var runtimeDeviceName = string.IsNullOrWhiteSpace(screen.DeviceName)
                ? $"monitor-{index + 1}"
                : screen.DeviceName;
            identities.TryGetValue(runtimeDeviceName, out var identity);
            var monitorId = identity?.StableId ?? runtimeDeviceName;
            return new MonitorWorkArea(
                monitorId,
                screen.Primary,
                workArea.Left,
                workArea.Top,
                workArea.Width,
                workArea.Height,
                GetDpiScale(screen),
                runtimeDeviceName,
                identity?.IdentitySource ?? "runtime-device-name");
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

        var rootScale = Math.Max(primary.DpiScale, 0.01);
        var physicalBounds = new FenceBounds(left, top, right - left, bottom - top);
        return new DesktopLayout(
            primary.MonitorId,
            areas,
            new FenceBounds(
                left / rootScale,
                top / rootScale,
                (right - left) / rootScale,
                (bottom - top) / rootScale),
            physicalBounds,
            rootScale);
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
            monitor.DipWidth,
            monitor.DipHeight);
        return DesktopCoordinateMapper.MonitorLocalDipToCanvas(clamped, monitor, layout);
    }

    public static void SaveCanvasBounds(FenceConfig fence, FenceBounds canvasBounds, DesktopLayout layout)
    {
        var monitor = SelectMonitorForBounds(canvasBounds, layout);
        var localBounds = DesktopCoordinateMapper.CanvasToMonitorLocalDip(canvasBounds, monitor, layout);
        var relativeBounds = FenceBoundary.Clamp(
            localBounds.X,
            localBounds.Y,
            localBounds.Width,
            localBounds.Height,
            monitor.DipWidth,
            monitor.DipHeight);

        fence.MonitorId = monitor.MonitorId;
        fence.X = relativeBounds.X;
        fence.Y = relativeBounds.Y;
        fence.Width = relativeBounds.Width;
        fence.Height = relativeBounds.Height;
    }

    public static void CopyToConfig(DesktopLayout layout, MonitorLayoutConfig config)
    {
        config.PrimaryMonitorId = layout.PrimaryMonitorId;
        if (layout.WorkAreas.All(area =>
                !string.Equals(
                    area.IdentitySource,
                    "runtime-device-name",
                    StringComparison.OrdinalIgnoreCase)))
        {
            config.IdentityVersion = LegacyMonitorIdentityMigration.CurrentIdentityVersion;
        }
        config.WorkAreas.Clear();
        foreach (var area in layout.WorkAreas)
        {
            config.WorkAreas.Add(new MonitorWorkAreaConfig
            {
                MonitorId = area.MonitorId,
                RuntimeDeviceName = area.RuntimeDeviceName,
                IdentitySource = area.IdentitySource,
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
            .Select(area => new
            {
                Area = area,
                Intersection = GetIntersectionArea(
                    bounds,
                    DesktopCoordinateMapper.GetMonitorCanvasBounds(area, layout))
            })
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
        {
            var canvas = DesktopCoordinateMapper.GetMonitorCanvasBounds(area, layout);
            return centerX >= canvas.X &&
                centerX <= canvas.X + canvas.Width &&
                centerY >= canvas.Y &&
                centerY <= canvas.Y + canvas.Height;
        }) ??
            layout.FindPrimaryWorkArea();
    }

    private static double GetIntersectionArea(FenceBounds bounds, FenceBounds area)
    {
        var left = Math.Max(bounds.X, area.X);
        var top = Math.Max(bounds.Y, area.Y);
        var right = Math.Min(bounds.X + bounds.Width, area.X + area.Width);
        var bottom = Math.Min(bounds.Y + bounds.Height, area.Y + area.Height);
        return Math.Max(0, right - left) * Math.Max(0, bottom - top);
    }

    private static FenceBounds RepairFenceBounds(FenceConfig fence, MonitorWorkArea monitor)
    {
        var widthFallback = Math.Min(DefaultFenceWidth, Math.Max(1, monitor.DipWidth));
        var heightFallback = Math.Min(DefaultFenceHeight, Math.Max(1, monitor.DipHeight));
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

    private static double GetDpiScale(Forms.Screen screen)
    {
        var point = new NativePoint(
            screen.Bounds.Left + screen.Bounds.Width / 2,
            screen.Bounds.Top + screen.Bounds.Height / 2);
        var monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
        if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 && dpiX > 0)
        {
            return dpiX / 96d;
        }

        return 1;
    }

    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint
    {
        public NativePoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public int X { get; }
        public int Y { get; }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
}
