using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class StableDesktopCompactionService
{
    public static IReadOnlyList<NativeDesktopPoint> FindVisibleMemberPositions(
        AppConfig config,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout)
    {
        var memberIdentities = config.Fences
            .SelectMany(fence => fence.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .Where(identity => identity.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return snapshot.Items
            .Where(item => memberIdentities.Contains(
                NativeDesktopIdentity.Normalize(item.ShellIdentity)))
            .Where(item => desktopLayout.WorkAreas.Any(monitor =>
                IsOnMonitor(item.Position, snapshot, monitor)))
            .Select(item => item.Position)
            .Distinct()
            .ToList();
    }

    public static IReadOnlyDictionary<string, NativeDesktopPoint> CreateMoves(
        AppConfig config,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        IEnumerable<NativeDesktopPoint> vacatedPositions)
    {
        var vacancies = vacatedPositions.Distinct().ToList();
        if (vacancies.Count == 0)
        {
            return new Dictionary<string, NativeDesktopPoint>();
        }

        var memberIdentities = config.Fences
            .SelectMany(fence => fence.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .Where(identity => identity.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fenceBounds = config.Fences
            .Select(fence => ToScreenBounds(fence, desktopLayout))
            .ToList();
        var looseItems = snapshot.Items
            .Where(item => !memberIdentities.Contains(NativeDesktopIdentity.Normalize(item.ShellIdentity)))
            .ToList();
        var moves = new Dictionary<string, NativeDesktopPoint>(StringComparer.OrdinalIgnoreCase);

        foreach (var monitor in desktopLayout.WorkAreas)
        {
            var monitorVacancies = vacancies
                .Where(position => IsOnMonitor(position, snapshot, monitor))
                .ToList();
            if (monitorVacancies.Count == 0)
            {
                continue;
            }

            var monitorItems = looseItems
                .Where(item => IsOnMonitor(item.Position, snapshot, monitor))
                .OrderBy(item => item.Position.X)
                .ThenBy(item => item.Position.Y)
                .ThenBy(item => NativeDesktopIdentity.Normalize(item.ShellIdentity), StringComparer.OrdinalIgnoreCase)
                .ToList();
            var targetSlots = monitorItems
                .Select(item => item.Position)
                .Concat(monitorVacancies)
                .Distinct()
                .Where(position => !IntersectsFence(position, snapshot, fenceBounds))
                .OrderBy(position => position.X)
                .ThenBy(position => position.Y)
                .Take(monitorItems.Count)
                .ToList();
            if (targetSlots.Count < monitorItems.Count)
            {
                continue;
            }

            for (var index = 0; index < monitorItems.Count; index++)
            {
                if (monitorItems[index].Position == targetSlots[index])
                {
                    continue;
                }

                moves[NativeDesktopIdentity.Normalize(monitorItems[index].ShellIdentity)] = targetSlots[index];
            }
        }

        return moves;
    }

    private static bool IsOnMonitor(
        NativeDesktopPoint position,
        NativeDesktopSnapshot snapshot,
        MonitorWorkArea monitor)
    {
        var screenX = snapshot.ViewOriginScreen.X + position.X;
        var screenY = snapshot.ViewOriginScreen.Y + position.Y;
        return screenX >= monitor.X && screenX < monitor.Right &&
            screenY >= monitor.Y && screenY < monitor.Bottom;
    }

    private static bool IntersectsFence(
        NativeDesktopPoint position,
        NativeDesktopSnapshot snapshot,
        IReadOnlyList<FenceBounds> fences)
    {
        var left = snapshot.ViewOriginScreen.X + position.X;
        var top = snapshot.ViewOriginScreen.Y + position.Y;
        var right = left + Math.Max(48, snapshot.Spacing.X);
        var bottom = top + Math.Max(48, snapshot.Spacing.Y);
        return fences.Any(fence =>
            left < fence.X + fence.Width && right > fence.X &&
            top < fence.Y + fence.Height && bottom > fence.Y);
    }

    private static FenceBounds ToScreenBounds(FenceConfig fence, DesktopLayout desktopLayout)
    {
        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        var canvas = MonitorLayoutService.ToCanvasBounds(fence, desktopLayout);
        var topLeft = DesktopCoordinateMapper.CanvasToScreenPixels(canvas.X, canvas.Y, desktopLayout);
        return new FenceBounds(
            topLeft.X,
            topLeft.Y,
            canvas.Width * scale,
            canvas.Height * scale);
    }
}
