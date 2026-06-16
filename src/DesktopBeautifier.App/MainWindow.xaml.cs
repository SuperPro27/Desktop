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

    private void OnDesktopSurfaceDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (!HasFenceItemData(e))
        {
            return;
        }

        e.Effects = System.Windows.DragDropEffects.Move;
        e.Handled = true;
    }

    private void OnDesktopSurfaceDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (!TryGetDraggedFenceItem(e, out var sourceFenceId, out var sourceItemId) ||
            DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (viewModel.RemoveItem(sourceFenceId, sourceItemId))
        {
            RequestSave();
        }

        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _saveDebounced.Dispose();
        base.OnClosed(e);
    }

    private static bool HasFenceItemData(System.Windows.DragEventArgs e)
    {
        return e.Data.GetDataPresent(FenceDragData.SourceFenceIdFormat) &&
            e.Data.GetDataPresent(FenceDragData.SourceItemIdFormat);
    }

    private static bool TryGetDraggedFenceItem(System.Windows.DragEventArgs e, out string sourceFenceId, out string sourceItemId)
    {
        sourceFenceId = e.Data.GetData(FenceDragData.SourceFenceIdFormat) as string ?? string.Empty;
        sourceItemId = e.Data.GetData(FenceDragData.SourceItemIdFormat) as string ?? string.Empty;
        return sourceFenceId.Length > 0 && sourceItemId.Length > 0;
    }
}
