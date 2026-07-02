using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class AppConfigMigrator
{
    public const int CurrentVersion = 3;

    public static bool Migrate(AppConfig config)
    {
        var changed = false;
        if (config.Fences.Count == 0)
        {
            config.Fences.Add(new FenceConfig
            {
                Id = "default",
                Title = "默认分区"
            });
            changed = true;
        }

        if (config.Version < 2)
        {
            config.HideNativeDesktopIcons = true;
            if (config.Fences.Count > 0)
            {
                config.Fences[0].Items.Clear();
            }

            config.Version = 2;
            changed = true;
        }

        if (config.Version < CurrentVersion)
        {
            config.Version = CurrentVersion;
            changed = true;
        }

        return changed;
    }
}
