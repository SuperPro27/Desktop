using System.IO;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public interface IFenceMemberLayoutEngine
{
    bool ExpandFencesToFit(AppConfig config, NativeDesktopSnapshot snapshot, DesktopLayout desktopLayout);

    NativeDesktopFenceLayoutResult CreateLayout(
        AppConfig config,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout);
}

public sealed class FenceMemberLayoutEngine : IFenceMemberLayoutEngine
{
    private const double HeaderHeightDip = 36;
    private const double PaddingDip = 10;

    public bool ExpandFencesToFit(
        AppConfig config,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout)
    {
        var changed = false;
        var spacingX = Math.Max(48, snapshot.Spacing.X);
        var spacingY = Math.Max(48, snapshot.Spacing.Y);
        foreach (var fence in config.Fences)
        {
            var monitor = desktopLayout.FindWorkArea(fence.MonitorId) ?? desktopLayout.FindPrimaryWorkArea();
            var scale = Math.Max(0.01, monitor.DpiScale);
            var paddingPixels = PaddingDip * scale;
            var headerPixels = HeaderHeightDip * scale;
            var columns = Math.Max(1, (int)Math.Floor((fence.Width * scale - paddingPixels * 2) / spacingX));
            var existingMembers = fence.Items.Count(item => !string.IsNullOrWhiteSpace(item.ShellIdentity));
            var requiredRows = existingMembers == 0 ? 0 : (int)Math.Ceiling(existingMembers / (double)columns);
            var requiredHeight = (headerPixels + paddingPixels * 2 + requiredRows * spacingY) / scale;
            var maximumHeight = Math.Max(120, monitor.DipHeight - fence.Y);
            var targetHeight = Math.Min(maximumHeight, Math.Max(fence.Height, requiredHeight));
            if (targetHeight - fence.Height >= 0.5)
            {
                fence.Height = targetHeight;
                changed = true;
            }
        }

        return changed;
    }

    public NativeDesktopFenceLayoutResult CreateLayout(
        AppConfig config,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout)
    {
        var nativeItems = snapshot.Items.ToDictionary(
            item => NativeDesktopIdentity.Normalize(item.ShellIdentity),
            item => item,
            StringComparer.OrdinalIgnoreCase);
        var positions = new Dictionary<string, NativeDesktopPoint>(StringComparer.OrdinalIgnoreCase);
        var overflow = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var spacingX = Math.Max(48, snapshot.Spacing.X);
        var spacingY = Math.Max(48, snapshot.Spacing.Y);
        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        var padding = (int)Math.Round(PaddingDip * scale);
        var header = (int)Math.Round(HeaderHeightDip * scale);

        foreach (var fence in config.Fences)
        {
            var bounds = MonitorLayoutService.ToCanvasBounds(fence, desktopLayout);
            var topLeft = DesktopCoordinateMapper.CanvasToScreenPixels(bounds.X, bounds.Y, desktopLayout);
            var width = (int)Math.Round(bounds.Width * scale);
            var height = (int)Math.Round(bounds.Height * scale);
            var columns = Math.Max(0, (width - padding * 2) / spacingX);
            var rows = Math.Max(0, (height - header - padding * 2) / spacingY);
            var capacity = columns * rows;
            var ordered = OrderItems(fence)
                .Select(item => new { Item = item, Identity = NativeDesktopFenceLayoutService.ResolveIdentity(item) })
                .Where(item => item.Identity.Length > 0 && nativeItems.ContainsKey(item.Identity))
                .ToList();

            for (var index = 0; index < Math.Min(capacity, ordered.Count); index++)
            {
                var column = index % columns;
                var row = index / columns;
                var targetX = (int)Math.Round(topLeft.X - desktopLayout.PhysicalVirtualBounds.X) + padding + column * spacingX;
                var targetY = (int)Math.Round(topLeft.Y - desktopLayout.PhysicalVirtualBounds.Y) + header + padding + row * spacingY;
                positions[ordered[index].Identity] = new NativeDesktopPoint(targetX, targetY);
            }

            if (ordered.Count > capacity)
            {
                overflow[fence.Id] = ordered.Count - capacity;
            }
        }

        return new NativeDesktopFenceLayoutResult(positions, overflow);
    }

    public static IEnumerable<FenceItemConfig> OrderItems(FenceConfig fence)
    {
        return fence.SortMode switch
        {
            "name" => fence.Items.OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            "type" => fence.Items
                .OrderBy(item => item.Kind, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => Path.GetExtension(item.Path), StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            "modifiedTime" => fence.Items
                .OrderByDescending(GetLastWriteTimeUtc)
                .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            _ => fence.Items.OrderBy(item => item.ManualOrder)
        };
    }

    private static DateTime GetLastWriteTimeUtc(FenceItemConfig item)
    {
        return !string.IsNullOrWhiteSpace(item.Path) && (File.Exists(item.Path) || Directory.Exists(item.Path))
            ? File.GetLastWriteTimeUtc(item.Path)
            : DateTime.MinValue;
    }
}
