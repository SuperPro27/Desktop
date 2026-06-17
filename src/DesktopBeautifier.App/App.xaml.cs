using System.Windows;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DesktopBeautifier.App;

public partial class App : System.Windows.Application
{
    private Forms.NotifyIcon? _trayIcon;
    private readonly DesktopIconVisibilityService _desktopIconVisibility = new();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var store = ConfigStore.CreateDefault();
        var config = await store.LoadAsync();
        EnsureDefaultItems(config);
        var migrated = MigrateDesktopTakeoverConfig(config);
        var desktopItems = DesktopSyncService.CreateVirtualDesktopItems(config, DesktopScanner.CreateDefault().Scan()).ToList();
        if (migrated)
        {
            await store.SaveAsync(config);
        }

        var viewModel = new MainViewModel(config, desktopItems);
        var window = new MainWindow(viewModel, store, config);
        MainWindow = window;
        if (config.HideNativeDesktopIcons)
        {
            _desktopIconVisibility.TrySetVisible(false);
        }

        SetupTrayIcon(window, viewModel, config);
        window.Show();
        window.SetDesktopSurfaceHitTestingEnabled(DesktopWindowHost.TryAttachToDesktop(window));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _desktopIconVisibility.TrySetVisible(true);
        _trayIcon?.Dispose();
        base.OnExit(e);
    }

    private static void EnsureDefaultItems(AppConfig config)
    {
        if (config.Fences.Count == 0)
        {
            config.Fences.Add(new FenceConfig
            {
                Id = "default",
                Title = "默认分区"
            });
        }
    }

    private static bool MigrateDesktopTakeoverConfig(AppConfig config)
    {
        if (config.Version >= 2)
        {
            return false;
        }

        config.Version = 2;
        config.HideNativeDesktopIcons = true;
        if (config.Fences.Count > 0)
        {
            config.Fences[0].Items.Clear();
        }

        return true;
    }

    private void SetupTrayIcon(MainWindow window, MainViewModel viewModel, AppConfig config)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("新建分区", null, (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                viewModel.AddFence();
                window.RequestSave();
            });
        });
        menu.Items.Add("退出", null, (_, _) => Dispatcher.Invoke(Shutdown));

        var hideDesktopIconsItem = new Forms.ToolStripMenuItem("隐藏桌面图标")
        {
            CheckOnClick = true,
            Checked = config.HideNativeDesktopIcons
        };
        hideDesktopIconsItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                config.HideNativeDesktopIcons = hideDesktopIconsItem.Checked;
                _desktopIconVisibility.TrySetVisible(!config.HideNativeDesktopIcons);
                window.RequestSave();
            });
        };
        menu.Items.Insert(Math.Max(0, menu.Items.Count - 1), hideDesktopIconsItem);

        _trayIcon = new Forms.NotifyIcon
        {
            Text = "Desktop Beautifier",
            Icon = Drawing.SystemIcons.Application,
            ContextMenuStrip = menu,
            Visible = true
        };
    }
}
