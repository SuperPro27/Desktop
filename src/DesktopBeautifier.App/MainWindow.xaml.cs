using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;
using DesktopBeautifier.Views;

namespace DesktopBeautifier.App;

public partial class MainWindow : Window
{
    private readonly ConfigStore _store;
    private readonly AppConfig _config;
    private readonly DebouncedAction _saveDebounced;
    private readonly DesktopScanner _desktopScanner;
    private readonly DesktopFolderWatcher _desktopFolderWatcher;
    private readonly FileLauncher _launcher = new();
    private readonly ShellContextMenuService _shellContextMenu = new();
    private System.Windows.Point _virtualDragStart;
    private FenceItemConfig? _virtualDragItem;
    private bool _suppressVirtualClick;

    public MainWindow(MainViewModel viewModel, ConfigStore store, AppConfig config, DesktopScanner desktopScanner)
    {
        InitializeComponent();
        DataContext = viewModel;
        _store = store;
        _config = config;
        _desktopScanner = desktopScanner;
        _saveDebounced = new DebouncedAction(TimeSpan.FromMilliseconds(500), () => _store.SaveAsync(_config));
        _desktopFolderWatcher = DesktopFolderWatcher.CreateDefault(SyncDesktopItemsFromWatcherAsync);
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        DesktopSurface.AddHandler(
            UIElement.MouseLeftButtonDownEvent,
            new System.Windows.Input.MouseButtonEventHandler(OnDesktopSurfaceMouseLeftButtonDown),
            handledEventsToo: true);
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

        if (DesktopMouseInteraction.ShouldOpenFromMouseDown(e.ClickCount))
        {
            _suppressVirtualClick = true;
            _virtualDragItem = null;
            _launcher.Open(item.Path);
            e.Handled = true;
            return;
        }

        _virtualDragStart = e.GetPosition(this);
        _virtualDragItem = item;
        _suppressVirtualClick = false;
        SelectItem(item);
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

        _suppressVirtualClick = true;
        SetDesktopDragSurfaceActive(true);
        try
        {
            System.Windows.DragDrop.DoDragDrop(
                dragSource,
                FenceDragData.CreateVirtualDesktopItemData(_virtualDragItem),
                System.Windows.DragDropEffects.Move);
        }
        finally
        {
            SetDesktopDragSurfaceActive(false);
            _virtualDragItem = null;
        }
    }

    public void SetDesktopDragSurfaceActive(bool isActive)
    {
        ApplyDesktopSurfaceBrush(isActive);
    }

    private void ApplyDesktopSurfaceBrush(bool isHitTestingEnabled)
    {
        var brush = DesktopDragSurface.GetBrush(isHitTestingEnabled);
        Background = brush;
        DesktopSurface.Background = brush;
    }

    private void OnVirtualItemMouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_suppressVirtualClick)
        {
            _suppressVirtualClick = false;
            return;
        }

        _virtualDragItem = null;
    }

    private void OnVirtualItemMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FenceItemConfig item)
        {
            return;
        }

        SelectItem(item);
        e.Handled = true;

        var screenPoint = PointToScreen(e.GetPosition(this));
        if (_shellContextMenu.TryShow(item.Path, this, screenPoint))
        {
            ScheduleDesktopSync(item.Path);
        }
        else
        {
            ShowFallbackItemMenu(item.Path);
        }
    }

    private void OnDesktopSurfaceMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var isInsideIcon = FindAncestor<FenceItemConfig>(e.OriginalSource as DependencyObject) is not null;
        var isInsideFence = FindAncestor<FenceControl>(e.OriginalSource as DependencyObject) is not null;
        if (DesktopMouseInteraction.ShouldClearSelection(isInsideIcon, isInsideFence))
        {
            viewModel.ClearSelection();
        }
    }

    private void OnDesktopSurfacePreviewDragOver(object sender, System.Windows.DragEventArgs e)
    {
        HandleDesktopSurfaceDragOver(e);
    }

    private void OnDesktopSurfacePreviewDrop(object sender, System.Windows.DragEventArgs e)
    {
        HandleDesktopSurfaceDrop(e);
    }

    private void OnDesktopSurfaceDragOver(object sender, System.Windows.DragEventArgs e)
    {
        HandleDesktopSurfaceDragOver(e);
    }

    private void OnDesktopSurfaceDrop(object sender, System.Windows.DragEventArgs e)
    {
        HandleDesktopSurfaceDrop(e);
    }

    private void HandleDesktopSurfaceDragOver(System.Windows.DragEventArgs e)
    {
        if (!DesktopDropTarget.ShouldHandle(e.OriginalSource, e.Data))
        {
            return;
        }

        e.Effects = System.Windows.DragDropEffects.Move;
        e.Handled = true;
    }

    private void HandleDesktopSurfaceDrop(System.Windows.DragEventArgs e)
    {
        if (!DesktopDropTarget.ShouldHandle(e.OriginalSource, e.Data) ||
            !TryGetDraggedFenceItem(e, out var sourceFenceId, out var sourceItemId) ||
            DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (viewModel.MoveItemToDesktop(sourceFenceId, sourceItemId))
        {
            RequestSave();
        }

        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _desktopFolderWatcher.Dispose();
        _saveDebounced.Dispose();
        base.OnClosed(e);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ClearSelection();
        }

        base.OnDeactivated(e);
    }

    private void SelectItem(FenceItemConfig item)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.SelectItem(item);
        }
    }

    public void ScheduleDesktopSync(string changedPath)
    {
        Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(300);
            if (SyncDesktopItemsFromScanner())
            {
                RequestSave();
            }
        });
    }

    private async Task SyncDesktopItemsFromWatcherAsync()
    {
        await Dispatcher.InvokeAsync(() =>
        {
            if (SyncDesktopItemsFromScanner())
            {
                RequestSave();
            }
        });
    }

    private bool SyncDesktopItemsFromScanner()
    {
        return DataContext is MainViewModel viewModel && viewModel.SyncDesktopItems(_desktopScanner.Scan());
    }

    private void ShowFallbackItemMenu(string path)
    {
        var menu = new ContextMenu();
        menu.Items.Add(CreateMenuItem("打开", () => _launcher.Open(path)));
        menu.Items.Add(CreateMenuItem("打开文件位置", () => OpenContainingFolder(path)));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("属性", () => OpenProperties(path)));
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    private static MenuItem CreateMenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private static void OpenContainingFolder(string path)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
        {
            UseShellExecute = true
        });
    }

    private static void OpenProperties(string path)
    {
        Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            Verb = "properties"
        });
    }

    private static object? FindAncestor<T>(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is T matchedElement)
            {
                return matchedElement;
            }

            if (source is FrameworkElement { DataContext: T matchedContext })
            {
                return matchedContext;
            }

            source = GetParent(source);
        }

        return null;
    }

    private static DependencyObject? GetParent(DependencyObject source)
    {
        if (source is FrameworkElement { Parent: DependencyObject logicalParent })
        {
            return logicalParent;
        }

        return source is Visual or Visual3D ? VisualTreeHelper.GetParent(source) : null;
    }

    private static bool TryGetDraggedFenceItem(System.Windows.DragEventArgs e, out string sourceFenceId, out string sourceItemId)
    {
        sourceFenceId = e.Data.GetData(FenceDragData.SourceFenceIdFormat) as string ?? string.Empty;
        sourceItemId = e.Data.GetData(FenceDragData.SourceItemIdFormat) as string ?? string.Empty;
        return sourceFenceId.Length > 0 && sourceItemId.Length > 0;
    }
}
