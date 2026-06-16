using System.Windows;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var store = ConfigStore.CreateDefault();
        var config = await store.LoadAsync();
        EnsureDefaultItems(config);

        var viewModel = new MainViewModel(config);
        var window = new MainWindow(viewModel, store, config);
        MainWindow = window;
        window.Show();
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
}
