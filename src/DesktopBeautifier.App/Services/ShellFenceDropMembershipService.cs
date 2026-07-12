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

        var beforeLists = config.Fences.ToDictionary(fence => fence, fence => fence.Items.ToList());
        var beforeOrders = config.Fences
            .SelectMany(fence => fence.Items)
            .Distinct()
            .ToDictionary(item => item, item => item.ManualOrder);
        var beforeHeights = config.Fences.ToDictionary(fence => fence, fence => fence.Height);

        try
        {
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

                target.Items.Add(member);
            }

            Reindex(config);
            _ = layoutEngine.ExpandFencesToFit(config, snapshot, desktopLayout);
            var positions = layoutEngine.CreateLayout(config, snapshot, desktopLayout).Positions;
            if (positions.Count > 0 && !gateway.TryPositionItems(positions))
            {
                error = gateway.LastError ?? "Explorer 拒绝应用分区成员位置。";
                Restore(config, beforeLists, beforeOrders, beforeHeights);
                return false;
            }

            if (!gateway.TrySetItemsVisible(identities, visible: false))
            {
                _ = gateway.TryPositionItems(identities.ToDictionary(
                    identity => identity,
                    identity => nativeItems[identity].Position,
                    StringComparer.OrdinalIgnoreCase));
                _ = gateway.TrySetItemsVisible(identities, visible: true);
                error = gateway.LastError ?? "Explorer 拒绝隐藏已移交给分区的原生图标。";
                Restore(config, beforeLists, beforeOrders, beforeHeights);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            Restore(config, beforeLists, beforeOrders, beforeHeights);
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

    private static void Restore(
        AppConfig config,
        IReadOnlyDictionary<FenceConfig, List<FenceItemConfig>> beforeLists,
        IReadOnlyDictionary<FenceItemConfig, int> beforeOrders,
        IReadOnlyDictionary<FenceConfig, double> beforeHeights)
    {
        foreach (var fence in config.Fences)
        {
            fence.Items.Clear();
            fence.Items.AddRange(beforeLists[fence]);
            fence.Height = beforeHeights[fence];
        }

        foreach (var pair in beforeOrders)
        {
            pair.Key.ManualOrder = pair.Value;
        }
    }
}
