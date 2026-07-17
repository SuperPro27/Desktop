using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public interface IFenceMemberReleaseService
{
    bool TryRelease(
        AppConfig config,
        string sourceFenceId,
        string sourceItemId,
        NativeDesktopPoint target,
        IDesktopFenceMemberViewHost memberViewHost,
        out string error);

    bool TryRelease(
        AppConfig config,
        string sourceFenceId,
        string sourceItemId,
        NativeDesktopPoint target,
        INativeDesktopGateway gateway,
        out string error);
}

public sealed class FenceMemberReleaseService : IFenceMemberReleaseService
{
    public bool TryRelease(
        AppConfig config,
        string sourceFenceId,
        string sourceItemId,
        NativeDesktopPoint target,
        IDesktopFenceMemberViewHost memberViewHost,
        out string error)
    {
        if (!TryFindMember(
            config,
            sourceFenceId,
            sourceItemId,
            out var sourceFence,
            out var item,
            out var identity,
            out error))
        {
            return false;
        }

        if (!memberViewHost.RestoreMember(identity, target))
        {
            error = memberViewHost.LastError ?? "无法把分区成员恢复到 Explorer 桌面视图。";
            return false;
        }

        RemoveMember(sourceFence, item);
        return true;
    }

    public bool TryRelease(
        AppConfig config,
        string sourceFenceId,
        string sourceItemId,
        NativeDesktopPoint target,
        INativeDesktopGateway gateway,
        out string error)
    {
        if (!TryFindMember(
            config,
            sourceFenceId,
            sourceItemId,
            out var sourceFence,
            out var item,
            out var identity,
            out error))
        {
            return false;
        }

        if (!gateway.TrySetItemsVisible([identity], visible: true))
        {
            error = gateway.LastError ?? "无法恢复分区成员的原生桌面视图。";
            return false;
        }

        if (!gateway.TryPositionItems(
            new Dictionary<string, NativeDesktopPoint>(StringComparer.OrdinalIgnoreCase)
            {
                [identity] = target
            }))
        {
            _ = gateway.TrySetItemsVisible([identity], visible: false);
            error = gateway.LastError ?? "无法把分区成员放回原生桌面。";
            return false;
        }

        RemoveMember(sourceFence, item);
        return true;
    }

    private static bool TryFindMember(
        AppConfig config,
        string sourceFenceId,
        string sourceItemId,
        out FenceConfig sourceFence,
        out FenceItemConfig item,
        out string identity,
        out string error)
    {
        sourceFence = config.Fences.FirstOrDefault(fence => fence.Id == sourceFenceId)!;
        item = sourceFence?.Items.FirstOrDefault(candidate => candidate.Id == sourceItemId)!;
        identity = string.Empty;
        if (sourceFence is null || item is null)
        {
            error = "找不到需要移出分区的成员。";
            return false;
        }

        identity = NativeDesktopFenceLayoutService.ResolveIdentity(item);
        if (identity.Length == 0)
        {
            error = "分区成员缺少有效的 Shell identity。";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static void RemoveMember(FenceConfig sourceFence, FenceItemConfig item)
    {
        sourceFence.Items.Remove(item);
        for (var index = 0; index < sourceFence.Items.Count; index++)
        {
            sourceFence.Items[index].ManualOrder = index;
        }
    }
}
