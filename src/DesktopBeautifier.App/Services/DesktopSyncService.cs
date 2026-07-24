using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class DesktopSyncService
{
    public static IEnumerable<FenceItemConfig> CreateVirtualDesktopItems(
        AppConfig config,
        IEnumerable<FenceItemConfig> desktopItems)
    {
        var fencedIdentities = config.Fences
            .SelectMany(fence => fence.Items)
            .Select(ShellItemIdentityComparer.EffectiveName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var desktopItem in desktopItems)
        {
            if (fencedIdentities.Contains(ShellItemIdentityComparer.EffectiveName(desktopItem)))
            {
                continue;
            }

            yield return new FenceItemConfig
            {
                Id = desktopItem.Id,
                Kind = desktopItem.Kind,
                Path = desktopItem.Path,
                ShellIdentity = desktopItem.ShellIdentity.Clone(),
                DisplayName = desktopItem.DisplayName,
                CoverImagePath = desktopItem.CoverImagePath
            };
        }
    }
}
