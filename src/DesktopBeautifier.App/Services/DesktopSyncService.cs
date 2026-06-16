using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class DesktopSyncService
{
    public static IEnumerable<FenceItemConfig> CreateVirtualDesktopItems(
        AppConfig config,
        IEnumerable<FenceItemConfig> desktopItems)
    {
        var fencedPaths = config.Fences
            .SelectMany(fence => fence.Items)
            .Select(item => item.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var desktopItem in desktopItems)
        {
            if (fencedPaths.Contains(desktopItem.Path))
            {
                continue;
            }

            yield return new FenceItemConfig
            {
                Id = desktopItem.Id,
                Kind = desktopItem.Kind,
                Path = desktopItem.Path,
                DisplayName = desktopItem.DisplayName,
                CoverImagePath = desktopItem.CoverImagePath
            };
        }
    }
}
