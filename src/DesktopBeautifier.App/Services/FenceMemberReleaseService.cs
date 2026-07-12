using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public interface IFenceMemberReleaseService
{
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
        INativeDesktopGateway gateway,
        out string error)
    {
        error = string.Empty;
        var sourceFence = config.Fences.FirstOrDefault(fence => fence.Id == sourceFenceId);
        var item = sourceFence?.Items.FirstOrDefault(candidate => candidate.Id == sourceItemId);
        if (sourceFence is null || item is null)
        {
            error = "找不到需要移出分区的成员。";
            return false;
        }

        var identity = NativeDesktopFenceLayoutService.ResolveIdentity(item);
        if (identity.Length == 0)
        {
            error = "分区成员缺少有效的 Shell 身份。";
            return false;
        }

        if (!gateway.TrySetItemsVisible([identity], visible: true))
        {
            error = gateway.LastError ?? "无法恢复分区成员的原生桌面绘制。";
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

        sourceFence.Items.Remove(item);
        for (var index = 0; index < sourceFence.Items.Count; index++)
        {
            sourceFence.Items[index].ManualOrder = index;
        }

        return true;
    }
}
