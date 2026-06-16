using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class DesktopSyncService
{
    public static int SyncIntoDefaultFence(AppConfig config, IEnumerable<FenceItemConfig> desktopItems)
    {
        if (config.Fences.Count == 0)
        {
            config.Fences.Add(new FenceConfig
            {
                Id = "default",
                Title = "默认分区"
            });
        }

        var existingPaths = config.Fences
            .SelectMany(fence => fence.Items)
            .Select(item => item.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var targetFence = config.Fences[0];
        var added = 0;

        foreach (var desktopItem in desktopItems)
        {
            if (!existingPaths.Add(desktopItem.Path))
            {
                continue;
            }

            targetFence.Items.Add(new FenceItemConfig
            {
                Id = desktopItem.Id,
                Kind = desktopItem.Kind,
                Path = desktopItem.Path,
                DisplayName = desktopItem.DisplayName,
                CoverImagePath = desktopItem.CoverImagePath
            });
            added++;
        }

        return added;
    }
}
