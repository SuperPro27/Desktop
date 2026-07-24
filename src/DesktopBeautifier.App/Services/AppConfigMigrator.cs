using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class AppConfigMigrator
{
    public const int CurrentVersion = 8;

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

        if (config.Version < 4)
        {
            // 旧版本的显示器快照混用了物理像素与 WPF DIP，保留用户布局并重新探测快照。
            config.MonitorLayout = new MonitorLayoutConfig();
            config.Version = 4;
            changed = true;
        }

        if (config.Version < 5)
        {
            foreach (var item in config.Fences.SelectMany(fence => fence.Items))
            {
                BackfillIdentity(item);
            }

            foreach (var layout in config.DesktopItemLayouts)
            {
                if ((layout.ShellIdentity is null ||
                     string.IsNullOrWhiteSpace(layout.ShellIdentity.ParsingName)) &&
                    !string.IsNullOrWhiteSpace(layout.Path))
                {
                    layout.ShellIdentity = ShellItemIdentity.FromFileSystemPath(layout.Path);
                }
            }

            config.Version = 5;
            changed = true;
        }

        if (config.Version < 6)
        {
            config.NativeDesktopLayout ??= new NativeDesktopLayoutConfig();
            foreach (var layout in config.DesktopItemLayouts)
            {
                layout.PositionResolved = false;
            }

            config.Version = 6;
            changed = true;
        }

        if (config.Version < 7)
        {
            config.NativeDesktopLayout ??= new NativeDesktopLayoutConfig();
            config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons = true;
            config.Version = 7;
            changed = true;
        }

        if (config.Version < 8)
        {
            config.MonitorLayout ??= new MonitorLayoutConfig();
            config.MonitorLayout.IdentityVersion = 0;
            config.Version = 8;
            changed = true;
        }

        return changed;
    }

    private static void BackfillIdentity(FenceItemConfig item)
    {
        if (string.IsNullOrWhiteSpace(item.ShellIdentity.ParsingName) &&
            !string.IsNullOrWhiteSpace(item.Path))
        {
            item.ShellIdentity = ShellItemIdentity.FromFileSystemPath(item.Path);
        }
    }
}
