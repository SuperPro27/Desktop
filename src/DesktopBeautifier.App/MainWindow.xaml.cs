using System.Windows;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.App;

public partial class MainWindow : Window
{
    private readonly ConfigStore _store;
    private readonly AppConfig _config;
    private readonly DebouncedAction _saveDebounced;

    public MainWindow(MainViewModel viewModel, ConfigStore store, AppConfig config)
    {
        InitializeComponent();
        DataContext = viewModel;
        _store = store;
        _config = config;
        _saveDebounced = new DebouncedAction(TimeSpan.FromMilliseconds(500), () => _store.SaveAsync(_config));
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
    }

    public void RequestSave()
    {
        _saveDebounced.Trigger();
    }

    protected override void OnClosed(EventArgs e)
    {
        _saveDebounced.Dispose();
        base.OnClosed(e);
    }
}
