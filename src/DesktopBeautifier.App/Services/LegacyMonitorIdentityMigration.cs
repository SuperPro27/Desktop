using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class LegacyMonitorIdentityMigration
{
    public const int CurrentIdentityVersion = 1;

    public static bool Migrate(AppConfig config, DesktopLayout currentLayout)
    {
        var saved = config.MonitorLayout;
        if (saved.IdentityVersion >= CurrentIdentityVersion)
        {
            return false;
        }

        if (currentLayout.WorkAreas.Any(area =>
                string.Equals(
                    area.IdentitySource,
                    "runtime-device-name",
                    StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var oldAreas = saved.WorkAreas.ToList();
        var mapping = BuildMapping(saved.PrimaryMonitorId, oldAreas, currentLayout);
        var changed = false;
        foreach (var fence in config.Fences)
        {
            changed |= RemapMonitorId(fence.MonitorId, value => fence.MonitorId = value, mapping);
        }

        foreach (var item in config.DesktopItemLayouts)
        {
            changed |= RemapMonitorId(item.MonitorId, value => item.MonitorId = value, mapping);
        }

        MonitorLayoutService.CopyToConfig(currentLayout, saved);
        return changed || oldAreas.Count > 0 || saved.IdentityVersion == CurrentIdentityVersion;
    }

    public static IReadOnlyDictionary<string, string> BuildMapping(
        string savedPrimaryMonitorId,
        IReadOnlyList<MonitorWorkAreaConfig> savedAreas,
        DesktopLayout currentLayout)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var currentByRuntimeName = currentLayout.WorkAreas
            .Where(area => !string.IsNullOrWhiteSpace(area.RuntimeDeviceName))
            .ToDictionary(area => area.RuntimeDeviceName, StringComparer.OrdinalIgnoreCase);
        var aliasesMatch = savedAreas.Count > 0 &&
            savedAreas.All(area => currentByRuntimeName.ContainsKey(area.MonitorId));
        var savedPrimaryRuntimeArea = currentByRuntimeName.GetValueOrDefault(savedPrimaryMonitorId);
        var displayNamesSwapped = aliasesMatch &&
            savedPrimaryRuntimeArea is not null &&
            !savedPrimaryRuntimeArea.IsPrimary;

        if (displayNamesSwapped)
        {
            result[savedPrimaryMonitorId] = currentLayout.PrimaryMonitorId;
            var remainingSaved = savedAreas
                .Where(area => !string.Equals(
                    area.MonitorId,
                    savedPrimaryMonitorId,
                    StringComparison.OrdinalIgnoreCase))
                .OrderBy(area => area.X)
                .ThenBy(area => area.Y)
                .ToList();
            var remainingCurrent = currentLayout.WorkAreas
                .Where(area => !area.IsPrimary)
                .OrderBy(area => area.X)
                .ThenBy(area => area.Y)
                .ToList();
            for (var index = 0; index < Math.Min(remainingSaved.Count, remainingCurrent.Count); index++)
            {
                result[remainingSaved[index].MonitorId] = remainingCurrent[index].MonitorId;
            }
        }

        foreach (var savedArea in savedAreas)
        {
            if (result.ContainsKey(savedArea.MonitorId))
            {
                continue;
            }

            if (currentByRuntimeName.TryGetValue(savedArea.MonitorId, out var aliasMatch))
            {
                result[savedArea.MonitorId] = aliasMatch.MonitorId;
                continue;
            }

            var geometryMatch = currentLayout.WorkAreas
                .OrderBy(area => GeometryDistance(savedArea, area))
                .FirstOrDefault();
            if (geometryMatch is not null)
            {
                result[savedArea.MonitorId] = geometryMatch.MonitorId;
            }
        }

        result.TryAdd("primary", currentLayout.PrimaryMonitorId);
        return result;
    }

    private static bool RemapMonitorId(
        string current,
        Action<string> assign,
        IReadOnlyDictionary<string, string> mapping)
    {
        if (!mapping.TryGetValue(current, out var target) ||
            string.Equals(current, target, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        assign(target);
        return true;
    }

    private static double GeometryDistance(MonitorWorkAreaConfig saved, MonitorWorkArea current)
    {
        return
            Math.Abs(saved.X - current.X) +
            Math.Abs(saved.Y - current.Y) +
            Math.Abs(saved.Width - current.Width) +
            Math.Abs(saved.Height - current.Height);
    }
}
