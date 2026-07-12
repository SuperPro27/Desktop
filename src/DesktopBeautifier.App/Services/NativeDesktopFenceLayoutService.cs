using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed record NativeDesktopFenceLayoutResult(
    IReadOnlyDictionary<string, NativeDesktopPoint> Positions,
    IReadOnlyDictionary<string, int> OverflowByFence);

public static class NativeDesktopFenceLayoutService
{
    // 保留该入口兼容已有测试和调用方；成员布局已由 FenceMemberLayoutEngine 负责。
    public static bool DisableSnapForTesting { get; set; }

    public static bool MigrateShellIdentities(AppConfig config, NativeDesktopSnapshot snapshot)
    {
        var identities = snapshot.Items.ToDictionary(
            item => NativeDesktopIdentity.Normalize(item.ShellIdentity),
            item => item.ShellIdentity,
            StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var item in config.Fences.SelectMany(fence => fence.Items))
        {
            if (!string.IsNullOrWhiteSpace(item.ShellIdentity))
            {
                continue;
            }

            var pathIdentity = NativeDesktopIdentity.Normalize(item.Path);
            if (identities.TryGetValue(pathIdentity, out var shellIdentity))
            {
                item.ShellIdentity = shellIdentity;
                changed = true;
            }
        }

        return changed;
    }

    public static NativeDesktopFenceLayoutResult CreateLayout(
        AppConfig config,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout)
    {
        return new FenceMemberLayoutEngine().CreateLayout(config, snapshot, desktopLayout);
    }

    public static string ResolveIdentity(FenceItemConfig item)
    {
        return NativeDesktopIdentity.Normalize(
            string.IsNullOrWhiteSpace(item.ShellIdentity) ? item.Path : item.ShellIdentity);
    }
}
