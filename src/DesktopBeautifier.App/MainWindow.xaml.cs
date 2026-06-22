using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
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
    private FenceViewModel? _activeFenceMenuFence;
    private IntPtr _lastForegroundHwnd;
    private bool _suppressVirtualClick;
    private const double FenceMenuWidth = 180;
    private const double FenceMenuHeight = 184;
    private const double FenceSubMenuWidth = 150;
    private const double FenceSubMenuItemHeight = 34;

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

    public void ShowFenceMenu(FenceViewModel fence, System.Windows.Point position)
    {
        _activeFenceMenuFence = fence;
        RefreshFenceMenuLabels();

        var placement = FenceMenuPlacement.Clamp(
            position.X,
            position.Y,
            FenceMenuWidth,
            FenceMenuHeight,
            GetDesktopWidth(),
            GetDesktopHeight());
        Canvas.SetLeft(FenceMenuPanel, placement.X);
        Canvas.SetTop(FenceMenuPanel, placement.Y);
        FenceSubMenuPanel.Visibility = Visibility.Collapsed;
        FenceMenuOverlay.Visibility = Visibility.Visible;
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
        if (IsFenceMenuElement(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (FenceMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseFenceMenu();
        }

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
        if (!_desktopWindowLayer.AttachToDesktop(this))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
            return;
        }

        WriteLayerTrace(_desktopWindowLayer.LastStatus);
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
        if (!_desktopWindowLayer.BringAboveDesktop(this))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
        }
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
        var shouldBringToDesktop = foregroundHwnd == IntPtr.Zero || isShellForeground;
        if (shouldBringToDesktop)
        {
            if (!_desktopWindowLayer.BringAboveDesktop(this))
            {
                WriteLayerTrace(_desktopWindowLayer.LastStatus);
            }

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
            if (!_desktopWindowLayer.DemoteBehindForegroundApplication(this))
            {
                WriteLayerTrace(_desktopWindowLayer.LastStatus);
            }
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

    private void OnMainWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape ||
            FenceMenuOverlay.Visibility != Visibility.Visible)
        {
            return;
        }

        CloseFenceMenu();
        e.Handled = true;
    }

    private void OnFenceMenuOverlayMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        CloseFenceMenu();
        e.Handled = true;
    }

    private void OnFenceMenuOverlayMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        CloseFenceMenu();
        e.Handled = true;
    }

    private void OnFenceMenuPanelMouseButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void OnFenceMenuSimpleItemMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        FenceSubMenuPanel.Visibility = Visibility.Collapsed;
    }

    private void OnFenceMenuIconDisplayMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        ShowFenceSubMenu(FenceMenuItemKind.IconDisplay, topOffset: 34);
    }

    private void OnFenceMenuSortModeMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        ShowFenceSubMenu(FenceMenuItemKind.SortMode, topOffset: 68);
    }

    private void OnFenceMenuRenameClick(object sender, RoutedEventArgs e)
    {
        if (_activeFenceMenuFence is not { } fence)
        {
            return;
        }

        CloseFenceMenu();
        var dialog = new RenameFenceWindow(fence.Title)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            fence.Rename(dialog.FenceTitle);
            RequestSave();
        }
    }

    private void OnFenceMenuNewFenceClick(object sender, RoutedEventArgs e)
    {
        CloseFenceMenu();
        if (DataContext is MainViewModel mainViewModel)
        {
            mainViewModel.AddFence();
            RequestSave();
        }
    }

    private void OnFenceMenuDeleteFenceClick(object sender, RoutedEventArgs e)
    {
        DeleteActiveFenceFromMenu();
    }

    private void ShowFenceSubMenu(FenceMenuItemKind parentKind, double topOffset)
    {
        if (_activeFenceMenuFence is null)
        {
            return;
        }

        FenceSubMenuItems.Children.Clear();
        var parent = FenceMenuModel.Create().Items.Single(item => item.Kind == parentKind);
        foreach (var child in parent.Children)
        {
            var button = new System.Windows.Controls.Button
            {
                Content = GetFenceMenuLabel(child),
                Style = (Style)Resources["FenceMenuButtonStyle"],
                Tag = child.Kind
            };
            button.Click += OnFenceSubMenuItemClick;
            FenceSubMenuItems.Children.Add(button);
        }

        var mainX = Canvas.GetLeft(FenceMenuPanel);
        var mainY = Canvas.GetTop(FenceMenuPanel);
        var subMenuHeight = parent.Children.Count * FenceSubMenuItemHeight + 2;
        var desiredX = mainX + FenceMenuWidth;
        if (desiredX + FenceSubMenuWidth + 8 > GetDesktopWidth())
        {
            desiredX = mainX - FenceSubMenuWidth;
        }

        var placement = FenceMenuPlacement.Clamp(
            desiredX,
            mainY + topOffset,
            FenceSubMenuWidth,
            subMenuHeight,
            GetDesktopWidth(),
            GetDesktopHeight());
        Canvas.SetLeft(FenceSubMenuPanel, placement.X);
        Canvas.SetTop(FenceSubMenuPanel, placement.Y);
        FenceSubMenuPanel.Visibility = Visibility.Visible;
    }

    private void OnFenceSubMenuItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: FenceMenuItemKind kind })
        {
            return;
        }

        ExecuteFenceMenuCommand(kind);
    }

    private void ExecuteFenceMenuCommand(FenceMenuItemKind kind)
    {
        if (_activeFenceMenuFence is not { } fence)
        {
            return;
        }

        CloseFenceMenu();
        switch (kind)
        {
            case FenceMenuItemKind.IconSmall:
                fence.SetIconSize("small");
                RequestSave();
                break;
            case FenceMenuItemKind.IconMedium:
                fence.SetIconSize("medium");
                RequestSave();
                break;
            case FenceMenuItemKind.IconLarge:
                fence.SetIconSize("large");
                RequestSave();
                break;
            case FenceMenuItemKind.ToggleLabels:
                fence.ToggleShowLabels();
                RequestSave();
                break;
            case FenceMenuItemKind.SortManual:
                fence.SetSortMode("manual");
                RequestSave();
                break;
            case FenceMenuItemKind.SortName:
                fence.SetSortMode("name");
                RequestSave();
                break;
            case FenceMenuItemKind.SortType:
                fence.SetSortMode("type");
                RequestSave();
                break;
            case FenceMenuItemKind.SortModifiedTime:
                fence.SetSortMode("modifiedTime");
                RequestSave();
                break;
        }
    }

    private void DeleteActiveFenceFromMenu()
    {
        if (_activeFenceMenuFence is not { } fence ||
            DataContext is not MainViewModel mainViewModel)
        {
            return;
        }

        CloseFenceMenu();
        var result = System.Windows.MessageBox.Show(
            this,
            "只会移除这个分区，不会删除里面的桌面图标或文件。确定删除吗？",
            "删除分区",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        mainViewModel.RemoveFence(fence);
        RequestSave();
    }

    private void RefreshFenceMenuLabels()
    {
        FenceRenameButton.Content = "重命名";
        FenceNewButton.Content = "新建分区";
        FenceDeleteButton.Content = "删除分区";
    }

    private string GetFenceMenuLabel(FenceMenuItemModel item)
    {
        if (_activeFenceMenuFence is not { } fence)
        {
            return item.Label;
        }

        var isChecked = item.Kind switch
        {
            FenceMenuItemKind.IconSmall => fence.IconSize == "small",
            FenceMenuItemKind.IconMedium => fence.IconSize == "medium",
            FenceMenuItemKind.IconLarge => fence.IconSize == "large",
            FenceMenuItemKind.ToggleLabels => fence.ShowLabels,
            FenceMenuItemKind.SortManual => fence.SortMode == "manual",
            FenceMenuItemKind.SortName => fence.SortMode == "name",
            FenceMenuItemKind.SortType => fence.SortMode == "type",
            FenceMenuItemKind.SortModifiedTime => fence.SortMode == "modifiedTime",
            _ => false
        };
        return isChecked ? $"✓ {item.Label}" : $"   {item.Label}";
    }

    private void CloseFenceMenu()
    {
        FenceMenuOverlay.Visibility = Visibility.Collapsed;
        FenceSubMenuPanel.Visibility = Visibility.Collapsed;
        FenceSubMenuItems.Children.Clear();
        _activeFenceMenuFence = null;
    }

    private static void WriteLayerTrace(string message)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DesktopBeautifier");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "startup-current.log"),
                $"{DateTime.Now:O} {message}{Environment.NewLine}");
        }
        catch
        {
        }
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

    private bool IsFenceMenuElement(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source == FenceMenuOverlay ||
                source == FenceMenuPanel ||
                source == FenceSubMenuPanel ||
                source == FenceSubMenuItems)
            {
                return true;
            }

            source = GetParent(source);
        }

        return false;
    }

    private static bool TryGetDraggedFenceItem(System.Windows.DragEventArgs e, out string sourceFenceId, out string sourceItemId)
    {
        sourceFenceId = e.Data.GetData(FenceDragData.SourceFenceIdFormat) as string ?? string.Empty;
        sourceItemId = e.Data.GetData(FenceDragData.SourceItemIdFormat) as string ?? string.Empty;
        return sourceFenceId.Length > 0 && sourceItemId.Length > 0;
    }
}
