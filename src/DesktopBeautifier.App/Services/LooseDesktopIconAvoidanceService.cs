namespace DesktopBeautifier.Services;

public static class LooseDesktopIconAvoidanceService
{
    public static IReadOnlyDictionary<string, NativeDesktopPoint> CreateMoves(
        NativeDesktopSnapshot snapshot,
        NativeFenceLayoutState layout,
        DesktopLayout desktopLayout)
    {
        var memberIdentities = layout.Members
            .Select(member => NativeDesktopIdentity.Normalize(member.ShellIdentity))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var memberSlots = layout.Members
            .Select(member => new ScreenRect(member.SlotLeft, member.SlotTop, member.SlotRight, member.SlotBottom))
            .ToList();
        if (memberSlots.Count == 0)
        {
            return new Dictionary<string, NativeDesktopPoint>();
        }

        var spacingX = Math.Max(48, snapshot.Spacing.X);
        var spacingY = Math.Max(48, snapshot.Spacing.Y);
        var desiredLoosePositions = layout.EffectiveLooseItems.ToDictionary(
            item => NativeDesktopIdentity.Normalize(item.ShellIdentity),
            item => new NativeDesktopPoint(item.X, item.Y),
            StringComparer.OrdinalIgnoreCase);
        var looseItems = snapshot.Items
            .Where(item => !memberIdentities.Contains(NativeDesktopIdentity.Normalize(item.ShellIdentity)))
            .Select(item =>
            {
                var identity = NativeDesktopIdentity.Normalize(item.ShellIdentity);
                var position = desiredLoosePositions.TryGetValue(identity, out var desired)
                    ? desired
                    : item.Position;
                return new LoosePlacement(
                item,
                new ScreenRect(
                    snapshot.ViewOriginScreen.X + position.X,
                    snapshot.ViewOriginScreen.Y + position.Y,
                    snapshot.ViewOriginScreen.X + position.X + spacingX,
                    snapshot.ViewOriginScreen.Y + position.Y + spacingY));
            })
            .ToList();
        var conflicts = new List<LoosePlacement>();
        var stableLooseSlots = new List<ScreenRect>();
        foreach (var item in looseItems)
        {
            if (memberSlots.Any(slot => slot.Intersects(item.Rect)) ||
                stableLooseSlots.Any(slot => slot.Intersects(item.Rect)))
            {
                conflicts.Add(item);
            }
            else
            {
                stableLooseSlots.Add(item.Rect);
            }
        }
        if (conflicts.Count == 0)
        {
            return new Dictionary<string, NativeDesktopPoint>();
        }

        var occupied = stableLooseSlots.Concat(memberSlots).ToList();
        var fenceBounds = layout.Fences
            .Select(fence => new ScreenRect(fence.Left, fence.Top, fence.Right, fence.Bottom))
            .ToList();
        var moves = new Dictionary<string, NativeDesktopPoint>(StringComparer.OrdinalIgnoreCase);

        foreach (var conflict in conflicts)
        {
            var candidate = EnumerateCandidates(desktopLayout, spacingX, spacingY)
                .Where(rect => !fenceBounds.Any(fence => fence.Intersects(rect)))
                .Where(rect => !occupied.Any(existing => existing.Intersects(rect)))
                .OrderBy(rect => Distance(rect, conflict.Rect))
                .FirstOrDefault();
            if (candidate.IsEmpty)
            {
                continue;
            }

            var identity = NativeDesktopIdentity.Normalize(conflict.Item.ShellIdentity);
            moves[identity] = new NativeDesktopPoint(
                candidate.Left - snapshot.ViewOriginScreen.X,
                candidate.Top - snapshot.ViewOriginScreen.Y);
            occupied.Add(candidate);
        }

        return moves;
    }

    private static IEnumerable<ScreenRect> EnumerateCandidates(
        DesktopLayout layout,
        int spacingX,
        int spacingY)
    {
        foreach (var area in layout.WorkAreas)
        {
            var left = (int)Math.Round(area.X);
            var top = (int)Math.Round(area.Y);
            var right = (int)Math.Round(area.Right);
            var bottom = (int)Math.Round(area.Bottom);
            for (var x = left; x + spacingX <= right; x += spacingX)
            {
                for (var y = top; y + spacingY <= bottom; y += spacingY)
                {
                    yield return new ScreenRect(x, y, x + spacingX, y + spacingY);
                }
            }
        }
    }

    private static long Distance(ScreenRect first, ScreenRect second) =>
        Math.Abs((long)first.Left - second.Left) + Math.Abs((long)first.Top - second.Top);

    private readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
    {
        public bool IsEmpty => Right <= Left || Bottom <= Top;

        public bool Intersects(ScreenRect other) =>
            Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;
    }

    private sealed record LoosePlacement(NativeDesktopItem Item, ScreenRect Rect);
}
