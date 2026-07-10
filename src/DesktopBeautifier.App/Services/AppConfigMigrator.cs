using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class AppConfigMigrator
{
    public const int CurrentVersion = 4;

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
            // 旧版本的显示器快照混用了物理像素与 WPF DIP，保留用户布局并重新探测快照。
            config.MonitorLayout = new MonitorLayoutConfig();
            config.Version = CurrentVersion;
            changed = true;
        }

        return changed;
    }
}
