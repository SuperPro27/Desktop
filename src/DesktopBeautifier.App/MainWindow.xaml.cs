using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Interop;
using System.Windows.Threading;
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
    private readonly DesktopWindowLayer _desktopWindowLayer = new();
    private readonly DispatcherTimer _desktopLayerMaintenanceTimer;
    private readonly FileLauncher _launcher = new();
    private readonly ShellContextMenuService _shellContextMenu = new();
    private System.Windows.Point _virtualDragStart;
    private FenceItemConfig? _virtualDragItem;
    private IntPtr _lastForegroundHwnd;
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
        _desktopLayerMaintenanceTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _desktopLayerMaintenanceTimer.Tick += (_, _) => MaintainDesktopLayer();
        var bounds = DesktopWindowBounds.FromWorkArea(SystemParameters.WorkArea);
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;
        if (viewModel.ConstrainFences(Width, Height))
        {
            RequestSave();
        }

        DesktopSurface.AddHandler(
            UIElement.MouseLeftButtonDownEvent,
            new System.Windows.Input.MouseButtonEventHandler(OnDesktopSurfaceMouseLeftButtonDown),
            handledEventsToo: true);
        SourceInitialized += OnSourceInitialized;
        StateChanged += OnWindowStateChanged;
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

    public bool SetFenceBounds(
        FenceViewModel fence,
        double x,
        double y,
        double width,
        double height)
    {
        return DataContext is MainViewModel viewModel &&
            viewModel.SetFenceBounds(fence, x, y, width, height, GetDesktopWidth(), GetDesktopHeight());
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
        SourceInitialized -= OnSourceInitialized;
        StateChanged -= OnWindowStateChanged;
        _desktopLayerMaintenanceTimer.Stop();
        _desktopFolderWatcher.Dispose();
        _saveDebounced.Dispose();
        base.OnClosed(e);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _desktopWindowLayer.AttachToDesktop(this);
        _lastForegroundHwnd = _desktopWindowLayer.GetCurrentForegroundWindow();
        _desktopLayerMaintenanceTimer.Start();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ClearSelection();
        }

        QueueDeferredLayerDemotionCheck();
        base.OnDeactivated(e);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (!DesktopWindowStatePolicy.ShouldRestore(WindowState))
        {
            return;
        }

        WindowState = WindowState.Normal;
        _desktopWindowLayer.BringAboveDesktop(this);
    }

    private void MaintainDesktopLayer()
    {
        if (DesktopWindowStatePolicy.ShouldRestore(WindowState))
        {
            WindowState = WindowState.Normal;
        }

        var ownHwnd = new WindowInteropHelper(this).Handle;
        if (ownHwnd == IntPtr.Zero)
        {
            return;
        }

        var foregroundHwnd = _desktopWindowLayer.GetCurrentForegroundWindow();
        var isShellForeground = DesktopWindowLayer.IsShellForeground(foregroundHwnd);
        var placement = DesktopWindowLayer.GetPlacementMode(
            ownHwnd,
            foregroundHwnd,
            isShellForeground);

        if (placement == DesktopWindowPlacementMode.DesktopTopmost)
        {
            _desktopWindowLayer.BringAboveDesktop(this);
            _lastForegroundHwnd = foregroundHwnd;
            return;
        }

        if (DesktopWindowLayer.ShouldDemoteForForegroundTransition(
            ownHwnd,
            _lastForegroundHwnd,
            foregroundHwnd,
            isShellForeground,
            isWindowTopmost: _desktopWindowLayer.IsWindowTopmost(ownHwnd),
            isWindowAboveForeground: _desktopWindowLayer.IsWindowAbove(ownHwnd, foregroundHwnd)))
        {
            _desktopWindowLayer.DemoteBehindForegroundApplication(this);
        }

        _lastForegroundHwnd = foregroundHwnd;
    }

    private void QueueDeferredLayerDemotionCheck()
    {
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(80);
            MaintainDesktopLayer();
            await Task.Delay(170);
            MaintainDesktopLayer();
        }, DispatcherPriority.Background);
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

    private double GetDesktopWidth()
    {
        return ActualWidth > 0 ? ActualWidth : Width;
    }

    private double GetDesktopHeight()
    {
        return ActualHeight > 0 ? ActualHeight : Height;
    }

    private void ShowFallbackItemMenu(string path)
    {
        var menu = new ContextMenu();
        var labels = ShellFallbackMenuLabels.Create();
        menu.Items.Add(CreateMenuItem(labels[0], () => _launcher.Open(path)));
        menu.Items.Add(CreateMenuItem(labels[1], () => OpenContainingFolder(path)));
        menu.Items.Add(CreateMenuItem(labels[2], () => OpenProperties(path)));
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
