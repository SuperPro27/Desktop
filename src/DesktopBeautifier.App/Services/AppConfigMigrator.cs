using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class AppConfigMigrator
{
    public const int CurrentVersion = 9;

    public static bool Migrate(AppConfig config)
    {
        var changed = false;
        if (config.Fences.Count == 0 && config.Version < CurrentVersion)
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

        if (config.Version < 4)
        {
            // 旧版本的显示器快照混用了物理像素与 WPF DIP，保留用户布局并重新探测快照。
            config.MonitorLayout = new MonitorLayoutConfig();
            config.Version = 4;
            changed = true;
        }

        if (config.Version < 5)
        {
            config.HideNativeDesktopIcons = false;
            foreach (var item in config.Fences.SelectMany(fence => fence.Items))
            {
                item.ShellIdentity = NativeDesktopIdentity.Normalize(item.Path);
            }

            config.Version = 5;
            changed = true;
        }

        if (config.Version < 6)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var fence in config.Fences)
            {
                var retained = new List<FenceItemConfig>();
                foreach (var item in fence.Items)
                {
                    var identity = NativeDesktopFenceLayoutService.ResolveIdentity(item);
                    if (identity.Length > 0 && seen.Add(identity))
                    {
                        retained.Add(item);
                    }
                }

                fence.Items.Clear();
                for (var order = 0; order < retained.Count; order++)
                {
                    retained[order].ManualOrder = order;
                    fence.Items.Add(retained[order]);
                }

                fence.ScrollOffsetRows = 0;
            }

            config.NativeFenceEnhancementMode = "off";
            config.Version = 6;
            changed = true;
        }

        if (config.Version < 7)
        {
            config.NativeFenceEnhancementMode = "on";
            config.Version = 7;
            changed = true;
        }

        if (config.Version < 8)
        {
            config.NativeFenceEnhancementMode = "native-layout";
            config.Version = 8;
            changed = true;
        }

        if (config.Version < 9)
        {
            config.NativeFenceEnhancementMode = "shell-proxy";
            config.Version = 9;
            changed = true;
        }

        return changed;
    }
}
