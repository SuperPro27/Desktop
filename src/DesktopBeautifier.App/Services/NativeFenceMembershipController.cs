using System.IO;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed record FenceDragTransaction(
    string Identity,
    string DisplayName,
    NativeDesktopPoint StartPosition,
    string? OriginalFenceId);

public sealed class FenceMembershipChange
{
    private readonly Dictionary<FenceConfig, List<FenceItemConfig>> _before;
    private readonly AppConfig _config;
    private readonly FenceConfig? _target;
    private readonly FenceItemConfig _item;
    private readonly int? _targetOrder;

    public FenceMembershipChange(
        AppConfig config,
        FenceConfig? target,
        FenceItemConfig item,
        int? targetOrder = null)
    {
        _config = config;
        _target = target;
        _item = item;
        _targetOrder = targetOrder;
        _before = config.Fences.ToDictionary(fence => fence, fence => fence.Items.ToList());
    }

    public bool HasChanges { get; private set; }

    public void Apply()
    {
        foreach (var fence in _config.Fences)
        {
            HasChanges |= fence.Items.RemoveAll(candidate =>
                string.Equals(
                    NativeDesktopFenceLayoutService.ResolveIdentity(candidate),
                    NativeDesktopFenceLayoutService.ResolveIdentity(_item),
                    StringComparison.OrdinalIgnoreCase)) > 0;
        }

        if (_target is not null)
        {
            var ordered = _target.Items.OrderBy(candidate => candidate.ManualOrder).ToList();
            var insertIndex = Math.Clamp(_targetOrder ?? ordered.Count, 0, ordered.Count);
            ordered.Insert(insertIndex, _item);
            _target.Items.Clear();
            for (var index = 0; index < ordered.Count; index++)
            {
                ordered[index].ManualOrder = index;
                _target.Items.Add(ordered[index]);
            }
            HasChanges = true;
        }
    }

    public void Revert()
    {
        foreach (var pair in _before)
        {
            pair.Key.Items.Clear();
            pair.Key.Items.AddRange(pair.Value);
        }
    }
}

public interface IFenceMembershipController
{
    FenceDragTransaction? BeginDrag(
        AppConfig config,
        NativeDesktopSnapshot snapshot,
        int screenX,
        int screenY);

    FenceMembershipChange? CompleteDrag(
        AppConfig config,
        FenceDragTransaction transaction,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        int screenX,
        int screenY);

    void Cancel();
}

public sealed class NativeFenceMembershipController : IFenceMembershipController
{
    private const double HeaderHeightDip = 36;
    private const double EdgeHysteresisDip = 24;

    public FenceDragTransaction? BeginDrag(
        AppConfig config,
        NativeDesktopSnapshot snapshot,
        int screenX,
        int screenY)
    {
        var item = snapshot.Items
            .Select(candidate => new
            {
                Item = candidate,
                Left = snapshot.ViewOriginScreen.X + candidate.Position.X,
                Top = snapshot.ViewOriginScreen.Y + candidate.Position.Y
            })
            .Where(candidate =>
                screenX >= candidate.Left &&
                screenX <= candidate.Left + snapshot.Spacing.X &&
                screenY >= candidate.Top &&
                screenY <= candidate.Top + snapshot.Spacing.Y)
            .OrderBy(candidate =>
                Math.Abs(screenX - (candidate.Left + snapshot.Spacing.X / 2d)) +
                Math.Abs(screenY - (candidate.Top + snapshot.Spacing.Y / 2d)))
            .Select(candidate => candidate.Item)
            .FirstOrDefault();
        if (item is null)
        {
            return null;
        }

        var identity = NativeDesktopIdentity.Normalize(item.ShellIdentity);
        var originalFence = config.Fences.FirstOrDefault(fence => fence.Items.Any(candidate =>
            string.Equals(
                NativeDesktopFenceLayoutService.ResolveIdentity(candidate),
                identity,
                StringComparison.OrdinalIgnoreCase)));
        return new FenceDragTransaction(identity, item.DisplayName, item.Position, originalFence?.Id);
    }

    public FenceMembershipChange? CompleteDrag(
        AppConfig config,
        FenceDragTransaction transaction,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        int screenX,
        int screenY)
    {
        var nativeItem = snapshot.Items.FirstOrDefault(item => string.Equals(
            NativeDesktopIdentity.Normalize(item.ShellIdentity),
            transaction.Identity,
            StringComparison.OrdinalIgnoreCase));
        if (nativeItem is null || nativeItem.Position == transaction.StartPosition)
        {
            return null;
        }

        var target = FindTargetFence(config, desktopLayout, screenX, screenY);
        var original = config.Fences.FirstOrDefault(fence => fence.Id == transaction.OriginalFenceId);
        if (target is null && original is not null && IsInsideExpandedFence(original, desktopLayout, screenX, screenY))
        {
            return null;
        }

        var existing = config.Fences.SelectMany(fence => fence.Items)
            .FirstOrDefault(item => string.Equals(
                NativeDesktopFenceLayoutService.ResolveIdentity(item),
                transaction.Identity,
                StringComparison.OrdinalIgnoreCase));
        var path = Path.IsPathFullyQualified(nativeItem.ShellIdentity) ? nativeItem.ShellIdentity : string.Empty;
        var member = existing ?? new FenceItemConfig
        {
            ShellIdentity = nativeItem.ShellIdentity,
            Path = path,
            DisplayName = nativeItem.DisplayName,
            Kind = Directory.Exists(path) ? "folder" : path.Length > 0 ? "file" : "shell"
        };
        member.ShellIdentity = nativeItem.ShellIdentity;
        if (original is null)
        {
            member.LastUnfencedX = transaction.StartPosition.X;
            member.LastUnfencedY = transaction.StartPosition.Y;
        }

        int? targetOrder = target is null
            ? null
            : GetTargetOrder(target, snapshot, desktopLayout, screenX, screenY);
        return new FenceMembershipChange(config, target, member, targetOrder);
    }

    public void Cancel()
    {
    }

    private static FenceConfig? FindTargetFence(
        AppConfig config,
        DesktopLayout desktopLayout,
        int screenX,
        int screenY)
    {
        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        return config.Fences.AsEnumerable().Reverse().FirstOrDefault(fence =>
        {
            var bounds = GetPhysicalBounds(fence, desktopLayout);
            return screenX >= bounds.Left && screenX <= bounds.Right &&
                screenY >= bounds.Top + HeaderHeightDip * scale && screenY <= bounds.Bottom;
        });
    }

    private static bool IsInsideExpandedFence(
        FenceConfig fence,
        DesktopLayout desktopLayout,
        int screenX,
        int screenY)
    {
        var bounds = GetPhysicalBounds(fence, desktopLayout);
        var margin = EdgeHysteresisDip * Math.Max(0.01, desktopLayout.RootDpiScale);
        return screenX >= bounds.Left - margin && screenX <= bounds.Right + margin &&
            screenY >= bounds.Top - margin && screenY <= bounds.Bottom + margin;
    }

    private static int GetTargetOrder(
        FenceConfig fence,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        int screenX,
        int screenY)
    {
        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        var bounds = GetPhysicalBounds(fence, desktopLayout);
        var spacingX = Math.Max(48, snapshot.Spacing.X);
        var spacingY = Math.Max(48, snapshot.Spacing.Y);
        var padding = 10 * scale;
        var columns = Math.Max(1, (int)Math.Floor(((bounds.Right - bounds.Left) - padding * 2) / spacingX));
        var column = Math.Max(0, (int)Math.Floor((screenX - bounds.Left - padding) / spacingX));
        var row = Math.Max(0, (int)Math.Floor((screenY - bounds.Top - HeaderHeightDip * scale - padding) / spacingY));
        return row * columns + Math.Min(column, columns - 1);
    }

    private static (double Left, double Top, double Right, double Bottom) GetPhysicalBounds(
        FenceConfig fence,
        DesktopLayout desktopLayout)
    {
        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        var bounds = MonitorLayoutService.ToCanvasBounds(fence, desktopLayout);
        var topLeft = DesktopCoordinateMapper.CanvasToScreenPixels(bounds.X, bounds.Y, desktopLayout);
        return (topLeft.X, topLeft.Y, topLeft.X + bounds.Width * scale, topLeft.Y + bounds.Height * scale);
    }
}
