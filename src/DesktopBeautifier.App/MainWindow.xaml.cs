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
    private readonly FileLauncher _launcher = new();
    private System.Windows.Point _virtualDragStart;
    private FenceItemConfig? _virtualDragItem;
    private bool _suppressVirtualClick;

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

    private void OnVirtualItemMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FenceItemConfig item)
        {
            return;
        }

        _virtualDragStart = e.GetPosition(this);
        _virtualDragItem = item;
        _suppressVirtualClick = false;
    }

    private void OnVirtualItemMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed ||
            _virtualDragItem is null ||
            sender is not DependencyObject dragSource)
        {
            return;
        }

        var current = e.GetPosition(this);
        if (Math.Abs(current.X - _virtualDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _virtualDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var data = new System.Windows.DataObject();
        data.SetData(System.Windows.DataFormats.FileDrop, new[] { _virtualDragItem.Path });
        data.SetData(FenceDragData.VirtualDesktopItemIdFormat, _virtualDragItem.Id);
        data.SetData(FenceDragData.SourcePathFormat, _virtualDragItem.Path);

        _suppressVirtualClick = true;
        System.Windows.DragDrop.DoDragDrop(dragSource, data, System.Windows.DragDropEffects.Move);
        _virtualDragItem = null;
    }

    private void OnVirtualItemMouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_suppressVirtualClick)
        {
            _suppressVirtualClick = false;
            return;
        }

        if ((sender as FrameworkElement)?.DataContext is FenceItemConfig item)
        {
            _launcher.Open(item.Path);
        }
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
