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

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var store = ConfigStore.CreateDefault();
        var config = await store.LoadAsync();
        EnsureDefaultItems(config);

        var viewModel = new MainViewModel(config);
        var window = new MainWindow(viewModel, store, config);
        MainWindow = window;
        SetupTrayIcon(window, viewModel);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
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

    private void SetupTrayIcon(MainWindow window, MainViewModel viewModel)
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

        _trayIcon = new Forms.NotifyIcon
        {
            Text = "Desktop Beautifier",
            Icon = Drawing.SystemIcons.Application,
            ContextMenuStrip = menu,
            Visible = true
        };
    }
}
