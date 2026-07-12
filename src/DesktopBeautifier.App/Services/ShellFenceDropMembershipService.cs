using System.IO;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public interface IShellFenceDropMembershipService
{
    bool TryCommit(
        AppConfig config,
        ShellFenceDropResult drop,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        INativeDesktopGateway gateway,
        IFenceMemberLayoutEngine layoutEngine,
        out string error);

    bool TryCommit(
        AppConfig config,
        ShellFenceDropResult drop,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        INativeDesktopGateway gateway,
        IFenceMemberLayoutEngine layoutEngine,
        out ShellFenceMembershipCommit? commit,
        out string error);
}

public sealed class ShellFenceMembershipCommit
{
    private readonly IReadOnlyDictionary<FenceConfig, List<FenceItemConfig>> _items;
    private readonly IReadOnlyDictionary<FenceItemConfig, int> _orders;
    private readonly IReadOnlyDictionary<FenceConfig, double> _heights;

    internal ShellFenceMembershipCommit(AppConfig config)
    {
        _items = config.Fences.ToDictionary(fence => fence, fence => fence.Items.ToList());
        _orders = config.Fences
            .SelectMany(fence => fence.Items)
            .Distinct()
            .ToDictionary(item => item, item => item.ManualOrder);
        _heights = config.Fences.ToDictionary(fence => fence, fence => fence.Height);
    }

    public void Revert()
    {
        foreach (var pair in _items)
        {
            pair.Key.Items.Clear();
            pair.Key.Items.AddRange(pair.Value);
            pair.Key.Height = _heights[pair.Key];
        }

        foreach (var pair in _orders)
        {
            pair.Key.ManualOrder = pair.Value;
        }
    }
}

public sealed class ShellFenceDropMembershipService : IShellFenceDropMembershipService
{
    public bool TryCommit(
        AppConfig config,
        ShellFenceDropResult drop,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        INativeDesktopGateway gateway,
        IFenceMemberLayoutEngine layoutEngine,
        out string error)
    {
        return TryCommit(
            config,
            drop,
            snapshot,
            desktopLayout,
            gateway,
            layoutEngine,
            out _,
            out error);
    }

    public bool TryCommit(
        AppConfig config,
        ShellFenceDropResult drop,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        INativeDesktopGateway gateway,
        IFenceMemberLayoutEngine layoutEngine,
        out ShellFenceMembershipCommit? commit,
        out string error)
    {
        commit = null;
        error = string.Empty;
        var target = config.Fences.FirstOrDefault(fence => fence.Id == drop.FenceId);
        if (target is null)
        {
            error = "目标分区已不存在。";
            return false;
        }

        var nativeItems = snapshot.Items.ToDictionary(
            item => NativeDesktopIdentity.Normalize(item.ShellIdentity),
            item => item,
            StringComparer.OrdinalIgnoreCase);
        var identities = drop.ShellIdentities
            .Select(NativeDesktopIdentity.Normalize)
            .Where(identity => identity.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (identities.Count == 0 || identities.Any(identity => !nativeItems.ContainsKey(identity)))
        {
            error = "拖入项目不是当前 Explorer 桌面的有效项目。";
            return false;
        }

        var pendingCommit = new ShellFenceMembershipCommit(config);

        try
        {
            var movingMembers = new List<FenceItemConfig>();
            foreach (var identity in identities)
            {
                var nativeItem = nativeItems[identity];
                var existing = config.Fences
                    .SelectMany(fence => fence.Items)
                    .FirstOrDefault(item => string.Equals(
                        NativeDesktopFenceLayoutService.ResolveIdentity(item),
                        identity,
                        StringComparison.OrdinalIgnoreCase));
                var member = existing ?? CreateMember(nativeItem);
                if (existing is null)
                {
                    member.LastUnfencedX = nativeItem.Position.X;
                    member.LastUnfencedY = nativeItem.Position.Y;
                }

                member.ShellIdentity = nativeItem.ShellIdentity;
                foreach (var fence in config.Fences)
                {
                    fence.Items.RemoveAll(item => string.Equals(
                        NativeDesktopFenceLayoutService.ResolveIdentity(item),
                        identity,
                        StringComparison.OrdinalIgnoreCase));
                }

                movingMembers.Add(member);
            }

            var orderedTarget = target.Items.OrderBy(item => item.ManualOrder).ToList();
            var insertIndex = Math.Clamp(
                GetTargetOrder(target, snapshot, desktopLayout, drop.ScreenX, drop.ScreenY),
                0,
                orderedTarget.Count);
            orderedTarget.InsertRange(insertIndex, movingMembers);
            target.Items.Clear();
            target.Items.AddRange(orderedTarget);

            Reindex(config);
            _ = layoutEngine.ExpandFencesToFit(config, snapshot, desktopLayout);
            commit = pendingCommit;
            return true;
        }
        catch (Exception ex)
        {
            pendingCommit.Revert();
            error = ex.Message;
            return false;
        }
    }

    private static FenceItemConfig CreateMember(NativeDesktopItem item)
    {
        var path = Path.IsPathFullyQualified(item.ShellIdentity) ? item.ShellIdentity : string.Empty;
        return new FenceItemConfig
        {
            ShellIdentity = item.ShellIdentity,
            Path = path,
            DisplayName = item.DisplayName,
            Kind = Directory.Exists(path) ? "folder" : path.Length > 0 ? "file" : "shell"
        };
    }

    private static void Reindex(AppConfig config)
    {
        foreach (var fence in config.Fences)
        {
            for (var index = 0; index < fence.Items.Count; index++)
            {
                fence.Items[index].ManualOrder = index;
            }
        }
    }

    private static int GetTargetOrder(
        FenceConfig fence,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        int screenX,
        int screenY)
    {
        const double headerHeightDip = 36;
        const double paddingDip = 10;
        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        var bounds = MonitorLayoutService.ToCanvasBounds(fence, desktopLayout);
        var topLeft = DesktopCoordinateMapper.CanvasToScreenPixels(bounds.X, bounds.Y, desktopLayout);
        var spacingX = Math.Max(48, snapshot.Spacing.X);
        var spacingY = Math.Max(48, snapshot.Spacing.Y);
        var width = Math.Max(1, bounds.Width * scale);
        var columns = Math.Max(1, (int)Math.Floor((width - paddingDip * scale * 2) / spacingX));
        var column = Math.Clamp(
            (int)Math.Floor((screenX - topLeft.X - paddingDip * scale) / spacingX),
            0,
            columns - 1);
        var row = Math.Max(0, (int)Math.Floor(
            (screenY - topLeft.Y - (headerHeightDip + paddingDip) * scale) / spacingY));
        return row * columns + column;
    }

}
