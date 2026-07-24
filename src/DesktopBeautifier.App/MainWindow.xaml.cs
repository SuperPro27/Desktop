using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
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
using Microsoft.Win32;

namespace DesktopBeautifier.App;

public partial class MainWindow : Window
{
    private const double DesktopIconWidth = 86;
    private const double DesktopIconHeight = 100;
    private readonly ConfigStore _store;
    private readonly AppConfig _config;
    private readonly DebouncedAction _saveDebounced;
    private readonly DesktopScanner _desktopScanner;
    private readonly DesktopLayoutSyncCoordinator _desktopLayoutSync;
    private readonly DesktopFolderWatcher _desktopFolderWatcher;
    private readonly DesktopWindowLayer _desktopWindowLayer = new();
    private readonly MonitorLayoutService _monitorLayoutService = new();
    private readonly MonitorTopologyStabilizer _monitorTopologyStabilizer;
    private readonly DispatcherTimer _displaySettingsDebounceTimer;
    private DesktopLayout _currentDesktopLayout;
    private readonly DispatcherTimer? _desktopLayerMaintenanceTimer;
    private readonly DispatcherTimer _showDesktopRecoveryTimer;
    private readonly FileLauncher _launcher = new();
    private readonly ShellContextMenuService _shellContextMenu = new();
    private readonly IShellItemCommandService _shellItemCommands = new ShellItemCommandService();
    private readonly IShellDragDropService _shellDragDrop = new ShellDragDropService();
    private readonly ShellContextMenuWarmupService _shellContextMenuWarmup;
    private readonly ContextMenuCoordinator _contextMenuCoordinator = new();
    private readonly DesktopClipboardService _clipboard = new();
    private readonly SemaphoreSlim _desktopSyncGate = new(1, 1);
    private int _desktopSyncPending;
    private readonly ItemImageLoadService _itemImageLoadService = new();
    private readonly CancellationTokenSource _imageLoadCancellation = new();
    private int _desktopZOrderRestorePending;
    private System.Windows.Point _virtualDragStart;
    private FenceItemConfig? _virtualDragItem;
    private FenceViewModel? _activeFenceMenuFence;
    private FenceViewModel? _activeCoverMenuFence;
    private FenceItemConfig? _activeCoverMenuItem;
    private FenceViewModel? _keyboardTargetFence;
    private GlobalMouseDownHook? _contextMenuMouseHook;
    private GlobalMouseDownHook? _keyboardInteractionMouseHook;
    private GlobalKeyboardHook? _keyboardHook;
    private ContextMenu? _fastItemMenu;
    private bool _suppressVirtualClick;
    private bool _isDesktopDragSurfaceActive;
    private bool _desktopKeyboardSessionActive;
    private System.Windows.Point _desktopMenuInvocationPosition;
    private bool _hasWarmedFenceMenu;
    private System.DateTime _lastIconDragOverTrigger = System.DateTime.MinValue;
    private volatile bool _hasSelectedItem;
    private volatile bool _isFenceMenuVisible;
    private volatile bool _isDesktopMenuVisible;
    private const double FenceMenuWidth = 180;
    private const double FenceMenuHeight = 180;
    private const double FenceSubMenuWidth = 150;
    private const double FenceSubMenuItemHeight = 34;
    private const double CoverMenuWidth = 132;
    private const double CoverMenuHeight = 78;
    private const double DesktopMenuWidth = 190;
    private const double DesktopMenuHeight = 218;

    public MainWindow(
        MainViewModel viewModel,
        ConfigStore store,
        AppConfig config,
        DesktopScanner desktopScanner,
        DesktopLayoutSyncCoordinator desktopLayoutSync,
        DesktopLayout startupLayout)
    {
        _shellContextMenuWarmup = new ShellContextMenuWarmupService(_shellContextMenu);
        InitializeComponent();
        DataContext = viewModel;
        _store = store;
        _config = config;
        _desktopScanner = desktopScanner;
        _desktopLayoutSync = desktopLayoutSync;
        _currentDesktopLayout = startupLayout;
        _monitorTopologyStabilizer = new MonitorTopologyStabilizer(_monitorLayoutService);
        _displaySettingsDebounceTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _displaySettingsDebounceTimer.Tick += OnDisplaySettingsDebounceTimerTick;
        ApplyTheme();
        _saveDebounced = new DebouncedAction(TimeSpan.FromMilliseconds(500), () => _store.SaveAsync(_config));
        _desktopFolderWatcher = DesktopFolderWatcher.CreateDefault(SyncDesktopItemsFromWatcherAsync);
        var desktopLayerMaintenanceInterval = DesktopLayerMaintenancePolicy.GetPeriodicInterval();
        if (desktopLayerMaintenanceInterval is not null)
        {
            _desktopLayerMaintenanceTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = desktopLayerMaintenanceInterval.Value
            };
            _desktopLayerMaintenanceTimer.Tick += (_, _) => MaintainDesktopLayer();
        }

        _showDesktopRecoveryTimer = new DispatcherTimer(DispatcherPriority.Send)
        {
            Interval = DesktopWindowStatePolicy.GetShowDesktopRecoveryDelay()
        };
        _showDesktopRecoveryTimer.Tick += OnShowDesktopRecoveryTimerTick;

        ApplyCurrentDesktopLayout();

        DesktopSurface.AddHandler(
            UIElement.MouseLeftButtonDownEvent,
            new System.Windows.Input.MouseButtonEventHandler(OnDesktopSurfaceMouseLeftButtonDown),
            handledEventsToo: true);
        DesktopSurface.AddHandler(
            UIElement.PreviewMouseRightButtonUpEvent,
            new System.Windows.Input.MouseButtonEventHandler(OnDesktopSurfaceMouseRightButtonUp),
            handledEventsToo: true);
        SourceInitialized += OnSourceInitialized;
        StateChanged += OnWindowStateChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    public void RequestSave()
    {
        _saveDebounced.Trigger();
    }

    public void RefreshNativeDesktopItemImages()
    {
        QueueItemImageWarmup();
    }

    public bool MoveDesktopItemToFence(FenceViewModel fence, string desktopItemId)
    {
        if (DataContext is not MainViewModel viewModel ||
            !viewModel.MoveDesktopItemToFence(fence.Id, desktopItemId, out var targetItem) ||
            targetItem is null)
        {
            return false;
        }

        QueueItemImageWarmup([CreateImageRequest(targetItem, fence.ViewMode)]);
        RequestSave();
        return true;
    }

    public bool MoveFenceItemToFence(
        string sourceFenceId,
        string sourceItemId,
        FenceViewModel targetFence)
    {
        if (DataContext is not MainViewModel viewModel ||
            !viewModel.MoveFenceItemToFence(
                sourceFenceId,
                sourceItemId,
                targetFence.Id,
                out var targetItem) ||
            targetItem is null)
        {
            return false;
        }

        QueueItemImageWarmup([CreateImageRequest(targetItem, targetFence.ViewMode)]);
        RequestSave();
        return true;
    }

    public void RefreshFenceItemImage(FenceViewModel fence, FenceItemConfig item)
    {
        QueueItemImageWarmup([CreateImageRequest(item, fence.ViewMode)]);
    }

    public void ApplyTheme()
    {
        ThemeStyleService.ApplyToResources(Resources, _config.Theme);
    }

    public void SetVirtualDesktopActive(bool active)
    {
        var visibility = active ? Visibility.Visible : Visibility.Collapsed;
        LooseDesktopItems.Visibility = visibility;
        DesktopFences.Visibility = visibility;
        if (!active && DataContext is MainViewModel viewModel)
        {
            viewModel.ClearSelection();
        }
    }

    public void StartShellContextMenuWarmup(IEnumerable<FenceItemConfig> desktopItems)
    {
        _shellContextMenuWarmup.Start(desktopItems, _config.Fences);
    }

    public void StartFenceMenuWarmup()
    {
        var timer = new DispatcherTimer(DispatcherPriority.ContextIdle)
        {
            Interval = TimeSpan.FromMilliseconds(800)
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            WarmUpFenceMenu();
        };
        timer.Start();
    }

    public void StartSteamArtworkWarmup()
    {
        QueueItemImageWarmup();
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
            _launcher.Open(item.ShellIdentity, new WindowInteropHelper(this).Handle);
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
            var result = _shellDragDrop.DoDragDrop(_virtualDragItem);
            if (!result.Started)
            {
                System.Windows.DragDrop.DoDragDrop(
                    dragSource,
                    FenceDragData.CreateVirtualDesktopItemData(_virtualDragItem),
                    System.Windows.DragDropEffects.Move);
            }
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
        double height,
        FenceSnapMode snapMode = FenceSnapMode.Move,
        FenceSnapState? snapState = null)
    {
        return DataContext is MainViewModel viewModel &&
            viewModel.SetFenceBounds(
                fence,
                x,
                y,
                width,
                height,
                GetDesktopWidth(),
                GetDesktopHeight(),
                snapMode: snapMode,
                snapState: snapState);
    }

    public bool PreviewFenceBounds(
        FenceViewModel fence,
        FenceBounds bounds,
        FenceSnapMode snapMode,
        FenceSnapState? snapState = null)
    {
        return DataContext is MainViewModel viewModel &&
            viewModel.PreviewFenceBounds(
                fence,
                bounds.X,
                bounds.Y,
                bounds.Width,
                bounds.Height,
                GetDesktopWidth(),
                GetDesktopHeight(),
                snapMode,
                snapState);
    }

    public bool CommitFenceBounds(
        FenceViewModel fence,
        FenceBounds bounds,
        FenceSnapMode snapMode,
        FenceSnapState? snapState = null)
    {
        var changed = SetFenceBounds(
            fence,
            bounds.X,
            bounds.Y,
            bounds.Width,
            bounds.Height,
            snapMode,
            snapState);
        if (changed)
        {
            RequestSave();
        }

        return changed;
    }

    public void ClearSnapGuides()
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ClearSnapGuides();
        }
    }

    public bool? ShowDialogOnPrimary(Window dialog)
    {
        PreparePrimaryWindow(dialog);
        var owner = CreatePrimaryAnchorWindow();
        try
        {
            owner.Show();
            dialog.Owner = owner;
            return dialog.ShowDialog();
        }
        finally
        {
            owner.Close();
            ScheduleDesktopLayerZOrderRestore();
        }
    }

    public void ShowWindowOnPrimary(Window window)
    {
        PreparePrimaryWindow(window);
        window.Owner ??= this;
        window.Show();
        ScheduleDesktopLayerZOrderRestore();
    }

    public MessageBoxResult ShowPrimaryMessageBox(
        string message,
        string caption,
        MessageBoxButton buttons,
        MessageBoxImage icon,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var owner = CreatePrimaryAnchorWindow();
        try
        {
            owner.Show();
            return System.Windows.MessageBox.Show(owner, message, caption, buttons, icon, defaultResult);
        }
        finally
        {
            owner.Close();
            ScheduleDesktopLayerZOrderRestore();
        }
    }

    public void ScheduleDesktopLayerZOrderRestore()
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
        {
            return;
        }

        if (Interlocked.Exchange(ref _desktopZOrderRestorePending, 1) != 0)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            Interlocked.Exchange(ref _desktopZOrderRestorePending, 0);
            if (!_desktopWindowLayer.RestoreDesktopZOrder(this))
            {
                WriteLayerTrace(_desktopWindowLayer.LastStatus);
            }
        }, DispatcherPriority.ApplicationIdle);
    }

    public FenceMenuPlacement ClampPopupToCurrentMonitor(
        System.Windows.Point canvasPosition,
        double popupWidth,
        double popupHeight)
    {
        return ScreenPlacementService.ClampPopupToMonitor(
            canvasPosition.X,
            canvasPosition.Y,
            popupWidth,
            popupHeight,
            GetCurrentWpfDesktopLayout());
    }

    public void ShowFenceMenu(FenceViewModel fence, System.Windows.Point position)
    {
        var stopwatch = Stopwatch.StartNew();
        FenceMenuTrace.Write($"ShowFenceMenu begin fence={fence.Id} x={position.X:F1} y={position.Y:F1}");
        CloseDesktopMenu("fence menu opened");
        CloseCoverMenu("fence menu opened");
        CloseFastItemMenu();
        if (FenceInteractionPolicy.ShouldSuspendDesktopKeyboardHooksForFenceMenu())
        {
            SuspendDesktopKeyboardMouseHookForFenceMenu();
        }

        if (FenceInteractionPolicy.ShouldKeepKeyboardHookForFenceMenu())
        {
            _keyboardHook ??= GlobalKeyboardHook.Start(OnGlobalKeyboardDown);
        }

        PrepareFenceMenu(fence, position);
        FenceMenuOverlay.Visibility = Visibility.Visible;
        _contextMenuCoordinator.Show(DesktopContextMenuKind.Fence);
        _isFenceMenuVisible = true;
        if (FenceInteractionPolicy.ShouldUseGlobalHooksForFenceMenu())
        {
            ScheduleContextMenuDismissHook();
        }

        FenceMenuOverlay.UpdateLayout();
        ScheduleDesktopLayerZOrderRestore();
        FenceMenuTrace.Write(
            $"ShowFenceMenu visible elapsedMs={stopwatch.ElapsedMilliseconds} overlay={FenceMenuOverlay.Visibility} " +
            $"menuLeft={Canvas.GetLeft(FenceMenuPanel):F1} menuTop={Canvas.GetTop(FenceMenuPanel):F1} " +
            $"menuSize={FenceMenuPanel.ActualWidth:F1}x{FenceMenuPanel.ActualHeight:F1} " +
            $"overlaySize={FenceMenuOverlay.ActualWidth:F1}x{FenceMenuOverlay.ActualHeight:F1}");
    }

    public void ShowCoverMenu(FenceViewModel fence, FenceItemConfig item, System.Windows.Point screenPoint)
    {
        CloseFenceMenu("cover menu opened");
        CloseDesktopMenu("cover menu opened");
        CloseFastItemMenu();
        _activeCoverMenuFence = fence;
        _activeCoverMenuItem = item;

        var position = PointFromScreen(screenPoint);
        var placement = FenceMenuPlacement.Clamp(
            position.X,
            position.Y,
            CoverMenuWidth,
            CoverMenuHeight,
            ScreenPlacementService.GetMonitorCanvasBoundsForPoint(
                position.X,
                position.Y,
                GetCurrentWpfDesktopLayout()));
        Canvas.SetLeft(CoverMenuPanel, placement.X);
        Canvas.SetTop(CoverMenuPanel, placement.Y);
        CoverMenuOverlay.Visibility = Visibility.Visible;
        _contextMenuCoordinator.Show(DesktopContextMenuKind.Cover);
        ScheduleContextMenuDismissHook();
        ScheduleDesktopLayerZOrderRestore();
    }

    private void ShowDesktopMenu(System.Windows.Point position)
    {
        _desktopMenuInvocationPosition = position;
        CloseFenceMenu("desktop menu opened");
        CloseCoverMenu("desktop menu opened");
        CloseFastItemMenu();
        PrepareDesktopMenu(position);
        DesktopMenuOverlay.Visibility = Visibility.Visible;
        _isDesktopMenuVisible = true;
        _contextMenuCoordinator.Show(DesktopContextMenuKind.Desktop);
        _keyboardHook ??= GlobalKeyboardHook.Start(OnGlobalKeyboardDown);
        ScheduleContextMenuDismissHook();
        ScheduleDesktopLayerZOrderRestore();
    }

    private void PrepareDesktopMenu(System.Windows.Point position)
    {
        var menu = DesktopMenuModel.Create(
            _config.HideNativeDesktopIcons,
            _config.StartWithWindows,
            _config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons);
        DesktopNewFenceButton.Content = menu.Items.Single(item => item.Kind == DesktopMenuItemKind.NewFence).Label;
        DesktopRefreshButton.Content = menu.Items.Single(item => item.Kind == DesktopMenuItemKind.RefreshDesktop).Label;
        DesktopAutoArrangeButton.Content = FormatCheckedMenuLabel(
            menu.Items.Single(item => item.Kind == DesktopMenuItemKind.ToggleAutoArrangeDesktopIcons));
        DesktopSettingsButton.Content = menu.Items.Single(item => item.Kind == DesktopMenuItemKind.Settings).Label;

        var showIcons = menu.Items.Single(item => item.Kind == DesktopMenuItemKind.ToggleNativeDesktopIcons);
        var startWithWindows = menu.Items.Single(item => item.Kind == DesktopMenuItemKind.ToggleStartWithWindows);
        DesktopShowIconsButton.Content = FormatCheckedMenuLabel(showIcons);
        DesktopStartWithWindowsButton.Content = FormatCheckedMenuLabel(startWithWindows);

        var placement = FenceMenuPlacement.Clamp(
            position.X,
            position.Y,
            DesktopMenuWidth,
            DesktopMenuHeight,
            ScreenPlacementService.GetMonitorCanvasBoundsForPoint(
                position.X,
                position.Y,
                GetCurrentWpfDesktopLayout()));
        Canvas.SetLeft(DesktopMenuPanel, placement.X);
        Canvas.SetTop(DesktopMenuPanel, placement.Y);
    }

    private static string FormatCheckedMenuLabel(DesktopMenuItemModel item)
    {
        return item.IsChecked ? $"✓ {item.Label}" : item.Label;
    }

    private void SuspendDesktopKeyboardMouseHookForFenceMenu()
    {
        _desktopKeyboardSessionActive = false;
        _keyboardInteractionMouseHook?.Dispose();
        _keyboardInteractionMouseHook = null;
        FenceMenuTrace.Write("Desktop keyboard mouse hook suspended for fence menu");
    }

    private void PrepareFenceMenu(FenceViewModel fence, System.Windows.Point position)
    {
        _activeFenceMenuFence = fence;
        RefreshFenceMenuLabels();

        var placement = FenceMenuPlacement.Clamp(
            position.X,
            position.Y,
            FenceMenuWidth,
            FenceMenuHeight,
            ScreenPlacementService.GetMonitorCanvasBoundsForPoint(
                position.X,
                position.Y,
                GetCurrentWpfDesktopLayout()));
        Canvas.SetLeft(FenceMenuPanel, placement.X);
        Canvas.SetTop(FenceMenuPanel, placement.Y);
        FenceSubMenuPanel.Visibility = Visibility.Collapsed;
        FenceSubMenuItems.Children.Clear();
    }

    private void WarmUpFenceMenu()
    {
        if (DataContext is not MainViewModel viewModel ||
            !FenceMenuWarmupPolicy.ShouldWarmUp(viewModel.Fences.Count, _hasWarmedFenceMenu) ||
            FenceMenuOverlay.Visibility == Visibility.Visible)
        {
            FenceMenuTrace.Write(
                $"WarmUpFenceMenu skipped warmed={_hasWarmedFenceMenu} visible={FenceMenuOverlay.Visibility}");
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        _hasWarmedFenceMenu = true;
        var previousFence = _activeFenceMenuFence;
        FenceMenuTrace.Write("WarmUpFenceMenu begin");

        try
        {
            PrepareFenceMenu(viewModel.Fences[0], new System.Windows.Point(-FenceMenuWidth, -FenceMenuHeight));
            FenceMenuOverlay.Visibility = Visibility.Hidden;

            var width = Math.Max(1, GetDesktopWidth());
            var height = Math.Max(1, GetDesktopHeight());
            FenceMenuOverlay.Measure(new System.Windows.Size(width, height));
            FenceMenuOverlay.Arrange(new Rect(0, 0, width, height));
            FenceMenuOverlay.UpdateLayout();
        }
        finally
        {
            FenceMenuOverlay.Visibility = Visibility.Collapsed;
            FenceSubMenuPanel.Visibility = Visibility.Collapsed;
            FenceSubMenuItems.Children.Clear();
            _activeFenceMenuFence = previousFence;
            FenceMenuTrace.Write($"WarmUpFenceMenu end elapsedMs={stopwatch.ElapsedMilliseconds}");
        }
    }

    public void SetKeyboardTargetFence(FenceViewModel fence)
    {
        _keyboardTargetFence = fence;
    }

    public void ClearKeyboardTargetFence(FenceViewModel fence)
    {
        if (ReferenceEquals(_keyboardTargetFence, fence))
        {
            _keyboardTargetFence = null;
        }
    }

    private void ApplyDesktopSurfaceBrush(bool isHitTestingEnabled)
    {
        _isDesktopDragSurfaceActive = isHitTestingEnabled;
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

    private void OnVirtualItemMouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FenceItemConfig item)
        {
            return;
        }

        SelectItem(item);
        e.Handled = true;

        var screenPoint = PointToScreen(e.GetPosition(this));
        if (!ShowNativeMoreOptions(item, screenPoint))
        {
            ShowFastItemMenu(item, screenPoint);
        }
    }

    private void OnDesktopSurfaceMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var isInsideMenu = IsAnyMenuElement(e.OriginalSource as DependencyObject);
        if (!DesktopMouseInteraction.ShouldStartKeyboardSession(isInsideMenu))
        {
            FenceMenuTrace.Write("Desktop mouse down inside fence menu ignored for keyboard session");
            return;
        }

        StartDesktopKeyboardSession();
        if (FenceMenuOverlay.Visibility == Visibility.Visible && !isInsideMenu)
        {
            CloseFenceMenu("desktop left click");
        }

        if (DesktopMenuOverlay.Visibility == Visibility.Visible && !isInsideMenu)
        {
            CloseDesktopMenu("desktop left click");
        }

        if (CoverMenuOverlay.Visibility == Visibility.Visible && !isInsideMenu)
        {
            CloseCoverMenu("desktop left click");
        }

        var isInsideIcon = FindAncestor<FenceItemConfig>(e.OriginalSource as DependencyObject) is not null;
        var isInsideFence = FindAncestor<FenceControl>(e.OriginalSource as DependencyObject) is not null;
        var shouldClearSelection = DesktopMouseInteraction.ShouldClearSelectionFromMouseDown(
            isInsideIcon,
            isInsideFence,
            isFenceContentBlank: false,
            isInsideMenu,
            _isDesktopDragSurfaceActive);
        FenceMenuTrace.Write(
            $"Desktop blank click icon={isInsideIcon} fence={isInsideFence} fenceBlank=False menu={isInsideMenu} dragging={_isDesktopDragSurfaceActive} clear={shouldClearSelection}");
        if (shouldClearSelection)
        {
            viewModel.ClearSelection();
        }
    }

    private void OnDesktopSurfaceMouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        var isInsideIcon = FindAncestor<FenceItemConfig>(source) is not null;
        var isInsideFence = FindAncestor<FenceControl>(source) is not null;
        var isInsideMenu = IsAnyMenuElement(source);

        if (!DesktopMouseInteraction.ShouldOpenDesktopMenu(
            isInsideIcon,
            isInsideFence,
            isInsideMenu,
            _isDesktopDragSurfaceActive))
        {
            return;
        }

        ShowDesktopMenu(e.GetPosition(this));
        e.Handled = true;
    }

    public void ClearSelectionFromFenceMouseDown(bool isInsideIcon, bool isFenceContentBlank)
    {
        var shouldClearSelection = DesktopMouseInteraction.ShouldClearSelectionFromMouseDown(
            isInsideIcon,
            isInsideFence: true,
            isFenceContentBlank,
            isInsideMenu: FenceMenuOverlay.Visibility == Visibility.Visible,
            isDragging: _isDesktopDragSurfaceActive);
        FenceMenuTrace.Write(
            $"Fence mouse down icon={isInsideIcon} fence=True fenceBlank={isFenceContentBlank} menu={FenceMenuOverlay.Visibility == Visibility.Visible} dragging={_isDesktopDragSurfaceActive} clear={shouldClearSelection}");
        if (shouldClearSelection && DataContext is MainViewModel viewModel)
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

        var now = System.DateTime.UtcNow;
        if ((now - _lastIconDragOverTrigger).TotalMilliseconds < 8.3)
        {
            return;
        }
        _lastIconDragOverTrigger = now;

        if (DataContext is MainViewModel viewModel && TryGetDraggedVirtualDesktopItem(e, out var virtualItemId))
        {
            var dropBounds = GetDesktopIconDropBounds(e);
            viewModel.MoveDesktopItem(virtualItemId, dropBounds);
        }
    }

    private void HandleDesktopSurfaceDrop(System.Windows.DragEventArgs e)
    {
        if (!DesktopDropTarget.ShouldHandle(e.OriginalSource, e.Data) ||
            DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var dropBounds = GetDesktopIconDropBounds(e);
        var changed = false;
        if (TryGetDraggedVirtualDesktopItem(e, out var virtualItemId))
        {
            changed = viewModel.MoveDesktopItem(virtualItemId, dropBounds);
        }
        else if (TryGetDraggedFenceItem(e, out var sourceFenceId, out var sourceItemId))
        {
            changed = viewModel.MoveItemToDesktop(sourceFenceId, sourceItemId, dropBounds);
        }

        if (changed)
        {
            RequestSave();
        }

        e.Handled = true;
    }

    private FenceBounds GetDesktopIconDropBounds(System.Windows.DragEventArgs e)
    {
        var position = e.GetPosition(this);
        var itemWidth = DataContext is MainViewModel viewModel
            ? viewModel.LooseDesktopItemWidth
            : DesktopIconWidth;
        var itemHeight = DataContext is MainViewModel currentViewModel
            ? currentViewModel.LooseDesktopItemHeight
            : DesktopIconHeight;
        return new FenceBounds(
            position.X - itemWidth / 2,
            position.Y - itemHeight / 2,
            itemWidth,
            itemHeight);
    }

    protected override void OnClosed(EventArgs e)
    {
        SourceInitialized -= OnSourceInitialized;
        StateChanged -= OnWindowStateChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _displaySettingsDebounceTimer.Stop();
        _displaySettingsDebounceTimer.Tick -= OnDisplaySettingsDebounceTimerTick;
        _desktopLayerMaintenanceTimer?.Stop();
        _showDesktopRecoveryTimer.Stop();
        _showDesktopRecoveryTimer.Tick -= OnShowDesktopRecoveryTimerTick;
        _contextMenuMouseHook?.Dispose();
        _keyboardInteractionMouseHook?.Dispose();
        _keyboardHook?.Dispose();
        _desktopFolderWatcher.Dispose();
        _imageLoadCancellation.Cancel();
        _itemImageLoadService.Dispose();
        _imageLoadCancellation.Dispose();
        _saveDebounced.Dispose();
        base.OnClosed(e);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _displaySettingsDebounceTimer.Stop();
            _displaySettingsDebounceTimer.Start();
        }, DispatcherPriority.Background);
    }

    private async void OnDisplaySettingsDebounceTimerTick(object? sender, EventArgs e)
    {
        _displaySettingsDebounceTimer.Stop();
        var expectedMonitorCount = Math.Max(
            _currentDesktopLayout.WorkAreas.Count,
            _config.MonitorLayout.WorkAreas.Count);
        _currentDesktopLayout = await _monitorTopologyStabilizer
            .GetStableSnapshotAsync(expectedMonitorCount);
        var bounds = ApplyCurrentDesktopLayout();
        ClearSnapGuides();
        if (!_desktopWindowLayer.ReattachIfNeeded(this, bounds))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var bounds = ApplyCurrentDesktopLayout();
        if (!_desktopWindowLayer.AttachToDesktop(this, bounds))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
            return;
        }

        WriteLayerTrace(_desktopWindowLayer.LastStatus);
        _desktopLayerMaintenanceTimer?.Start();

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.SelectionChanged += () =>
            {
                _hasSelectedItem = viewModel.GetSelectedItem() is not null;
            };
            _hasSelectedItem = viewModel.GetSelectedItem() is not null;
        }
        _isFenceMenuVisible = FenceMenuOverlay.Visibility == Visibility.Visible;
    }

    private DesktopWindowBounds ApplyCurrentDesktopLayout()
    {
        var layout = GetCurrentWpfDesktopLayout();
        var bounds = DesktopWindowBounds.FromLayout(layout);
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;

        if (DataContext is MainViewModel viewModel && viewModel.ApplyDesktopLayout(layout))
        {
            RequestSave();
        }
        return bounds;
    }

    private DesktopLayout GetCurrentWpfDesktopLayout()
    {
        return _currentDesktopLayout;
    }

    private void PreparePrimaryWindow(Window window)
    {
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        PlaceWindowOnPrimary(window);
        window.ContentRendered += (_, _) => PlaceWindowOnPrimary(window);
    }

    private void PlaceWindowOnPrimary(Window window)
    {
        var layout = GetCurrentWpfDesktopLayout();
        var placement = ScreenPlacementService.CenterInPrimary(
            ResolvePlacementWidth(window),
            ResolvePlacementHeight(window),
            layout);
        window.Left = Left + placement.X;
        window.Top = Top + placement.Y;
    }

    private Window CreatePrimaryAnchorWindow()
    {
        var anchor = new Window
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            AllowsTransparency = true,
            Opacity = 0,
            Width = 1,
            Height = 1
        };
        PlaceWindowOnPrimary(anchor);
        return anchor;
    }

    private bool? ShowOpenFileDialogOnPrimary(Microsoft.Win32.OpenFileDialog dialog)
    {
        var owner = CreatePrimaryAnchorWindow();
        try
        {
            owner.Show();
            return dialog.ShowDialog(owner);
        }
        finally
        {
            owner.Close();
            ScheduleDesktopLayerZOrderRestore();
        }
    }

    private static double ResolvePlacementWidth(Window window)
    {
        return GetFinitePositive(window.ActualWidth) ??
            GetFinitePositive(window.Width) ??
            GetFinitePositive(window.MinWidth) ??
            360;
    }

    private static double ResolvePlacementHeight(Window window)
    {
        return GetFinitePositive(window.ActualHeight) ??
            GetFinitePositive(window.Height) ??
            GetFinitePositive(window.MinHeight) ??
            220;
    }

    private static double? GetFinitePositive(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value) && value > 0
            ? value
            : null;
    }

    protected override void OnDeactivated(EventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ClearSelection();
        }

        if (FenceInteractionPolicy.ShouldCloseFenceMenuOnWindowDeactivated() &&
            FenceMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseFenceMenu("window deactivated");
        }

        if (CoverMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseCoverMenu("window deactivated");
        }

        if (DesktopMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseDesktopMenu("window deactivated");
        }

        if (FenceInteractionPolicy.ShouldEndKeyboardSessionOnWindowDeactivated())
        {
            EndDesktopKeyboardSession();
        }

        base.OnDeactivated(e);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (!DesktopWindowStatePolicy.ShouldRestore(WindowState))
        {
            return;
        }

        _showDesktopRecoveryTimer.Stop();
        _showDesktopRecoveryTimer.Start();
    }

    private void OnShowDesktopRecoveryTimerTick(object? sender, EventArgs e)
    {
        _showDesktopRecoveryTimer.Stop();
        WindowState = WindowState.Normal;
        var bounds = ApplyCurrentDesktopLayout();
        if (!_desktopWindowLayer.ReattachIfNeeded(this, bounds))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
        }
    }

    private void MaintainDesktopLayer()
    {
        DesktopWindowBounds bounds;
        if (DesktopWindowStatePolicy.ShouldRestore(WindowState))
        {
            WindowState = WindowState.Normal;
            bounds = ApplyCurrentDesktopLayout();
        }
        else
        {
            bounds = DesktopWindowBounds.FromLayout(GetCurrentWpfDesktopLayout());
        }

        if (!_desktopWindowLayer.ReattachIfNeeded(this, bounds))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
        }
    }

    private void OnMainWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape && CoverMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseCoverMenu("escape key");
            e.Handled = true;
            return;
        }

        if (e.Key == System.Windows.Input.Key.Escape && DesktopMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseDesktopMenu("escape key");
            e.Handled = true;
            return;
        }

        var command = DesktopKeyboardShortcuts.FromKey(e.Key, System.Windows.Input.Keyboard.Modifiers);
        if (!ShouldHandleKeyboardCommand(command))
        {
            return;
        }

        HandleKeyboardCommand(command);
        e.Handled = true;
    }

    private void OnDesktopMenuOverlayMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel viewModel &&
            DesktopMouseInteraction.ShouldClearSelection(false, false, false, _isDesktopDragSurfaceActive))
        {
            viewModel.ClearSelection();
        }

        CloseDesktopMenu("overlay left click");
        e.Handled = true;
    }

    private void OnDesktopMenuOverlayMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var position = e.GetPosition(this);
        var shouldReplay = FenceMenuInteractionPolicy.ShouldReplayRightClickAfterOverlayClose(
            IsDesktopMenuElement(e.OriginalSource as DependencyObject));
        CloseDesktopMenu("overlay right click");
        e.Handled = true;
        if (shouldReplay)
        {
            ReplayRightClickAfterOverlayClose(position);
        }
    }

    private void OnDesktopMenuPanelMouseButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void OnFenceMenuOverlayMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel viewModel &&
            DesktopMouseInteraction.ShouldClearSelection(false, false, false, _isDesktopDragSurfaceActive))
        {
            viewModel.ClearSelection();
        }

        CloseFenceMenu("overlay left click");
        e.Handled = true;
    }

    private void OnFenceMenuOverlayMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var position = e.GetPosition(this);
        var shouldReplay = FenceMenuInteractionPolicy.ShouldReplayRightClickAfterOverlayClose(
            IsFenceMenuElement(e.OriginalSource as DependencyObject));
        CloseFenceMenu("overlay right click");
        e.Handled = true;
        if (shouldReplay)
        {
            ReplayRightClickAfterOverlayClose(position);
        }
    }

    private void OnFenceMenuPanelMouseButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void OnCoverMenuOverlayMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        CloseCoverMenu("overlay left click");
        e.Handled = true;
    }

    private void OnCoverMenuOverlayMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var position = e.GetPosition(this);
        var shouldReplay = FenceMenuInteractionPolicy.ShouldReplayRightClickAfterOverlayClose(
            IsCoverMenuElement(e.OriginalSource as DependencyObject));
        CloseCoverMenu("overlay right click");
        e.Handled = true;
        if (shouldReplay)
        {
            ReplayRightClickAfterOverlayClose(position);
        }
    }

    private void OnCoverMenuPanelMouseButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void OnChooseCoverClick(object sender, RoutedEventArgs e)
    {
        ExecuteChooseCover();
        e.Handled = true;
    }

    private void OnChooseCoverPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        Dispatcher.BeginInvoke(ExecuteChooseCover, DispatcherPriority.Input);
    }

    private void ExecuteChooseCover()
    {
        if (_activeCoverMenuFence is not { } fence || _activeCoverMenuItem is not { } item)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择封面",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.ico",
            CheckFileExists = true,
            Multiselect = false
        };
        CloseCoverMenu("choose cover command");
        if (ShowOpenFileDialogOnPrimary(dialog) == true && fence.SetItemCover(item.Id, dialog.FileName))
        {
            QueueItemImageWarmup([CreateImageRequest(item, fence.ViewMode)]);
            RequestSave();
        }
    }

    private void OnClearCoverClick(object sender, RoutedEventArgs e)
    {
        ExecuteClearCover();
        e.Handled = true;
    }

    private void OnClearCoverPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        Dispatcher.BeginInvoke(ExecuteClearCover, DispatcherPriority.Input);
    }

    private void ExecuteClearCover()
    {
        if (_activeCoverMenuFence is { } fence &&
            _activeCoverMenuItem is { } item &&
            fence.ClearItemCover(item.Id))
        {
            RequestSave();
        }

        CloseCoverMenu("clear cover command");
    }

    private void OnFenceMenuSimpleItemMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        FenceSubMenuPanel.Visibility = Visibility.Collapsed;
    }

    private void OnFenceMenuIconDisplayMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        ShowFenceSubMenu(FenceMenuItemKind.IconDisplay, topOffset: 34);
    }

    private void OnFenceMenuViewModeMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        ShowFenceSubMenu(FenceMenuItemKind.ViewMode, topOffset: 68);
    }

    private void OnFenceMenuSortModeMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        ShowFenceSubMenu(FenceMenuItemKind.SortMode, topOffset: 102);
    }

    private void OnFenceMenuRenameClick(object sender, RoutedEventArgs e)
    {
        if (_activeFenceMenuFence is not { } fence)
        {
            return;
        }

        CloseFenceMenu("rename command");
        var dialog = new RenameFenceWindow(fence.Title);

        if (ShowDialogOnPrimary(dialog) == true)
        {
            fence.Rename(dialog.FenceTitle);
            RequestSave();
        }
    }

    private void OnFenceMenuNewFenceClick(object sender, RoutedEventArgs e)
    {
        CloseFenceMenu("new fence command");
        if (DataContext is MainViewModel mainViewModel)
        {
            mainViewModel.AddFence();
            RequestSave();
        }
    }

    private void OnDesktopMenuNewFenceClick(object sender, RoutedEventArgs e)
    {
        CloseDesktopMenu("new fence command");
        if (DataContext is MainViewModel mainViewModel)
        {
            mainViewModel.AddFence(ResolveMonitorIdForCanvasPoint(_desktopMenuInvocationPosition));
            RequestSave();
        }
    }

    private string ResolveMonitorIdForCanvasPoint(System.Windows.Point point)
    {
        var layout = GetCurrentWpfDesktopLayout();
        return layout.WorkAreas
            .Select(area => new
            {
                Area = area,
                Bounds = DesktopCoordinateMapper.GetMonitorCanvasBounds(area, layout)
            })
            .FirstOrDefault(candidate =>
                point.X >= candidate.Bounds.X &&
                point.X < candidate.Bounds.X + candidate.Bounds.Width &&
                point.Y >= candidate.Bounds.Y &&
                point.Y < candidate.Bounds.Y + candidate.Bounds.Height)
            ?.Area.MonitorId ??
            layout.PrimaryMonitorId;
    }

    private async void OnDesktopMenuRefreshClick(object sender, RoutedEventArgs e)
    {
        CloseDesktopMenu("refresh command");
        await SyncDesktopItemsFromScannerAsync();
    }

    private void OnDesktopMenuAutoArrangeClick(object sender, RoutedEventArgs e)
    {
        CloseDesktopMenu("auto arrange command");
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        viewModel.SetAutoArrangeLooseDesktopIcons(
            !_config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons);
        RequestSave();
    }

    private void OnDesktopMenuSettingsClick(object sender, RoutedEventArgs e)
    {
        CloseDesktopMenu("settings command");
        if (System.Windows.Application.Current is App app)
        {
            app.ShowSettingsWindow(this, _config, SettingsWindowSection.Visual);
        }
    }

    private void OnDesktopMenuShowIconsClick(object sender, RoutedEventArgs e)
    {
        CloseDesktopMenu("show icons command");
        if (System.Windows.Application.Current is App app)
        {
            app.SetNativeDesktopIconsVisible(_config.HideNativeDesktopIcons, this, _config);
        }
    }

    private void OnDesktopMenuStartWithWindowsClick(object sender, RoutedEventArgs e)
    {
        CloseDesktopMenu("startup command");
        if (System.Windows.Application.Current is App app)
        {
            app.SetStartWithWindows(!_config.StartWithWindows, this, _config);
        }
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
                Content = FenceMenuCommandService.GetLabel(child, _activeFenceMenuFence),
                Style = (Style)Resources["FenceMenuButtonStyle"],
                Tag = child.Kind
            };
            button.Click += OnFenceSubMenuItemClick;
            FenceSubMenuItems.Children.Add(button);
        }

        var mainX = Canvas.GetLeft(FenceMenuPanel);
        var mainY = Canvas.GetTop(FenceMenuPanel);
        var subMenuHeight = parent.Children.Count * FenceSubMenuItemHeight + 2;
        var placement = ScreenPlacementService.GetSubMenuPlacement(
            mainX,
            mainY,
            FenceMenuWidth,
            FenceSubMenuWidth,
            subMenuHeight,
            topOffset,
            GetCurrentWpfDesktopLayout());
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

        CloseFenceMenu($"menu command {kind}");
        if (FenceMenuCommandService.TryApply(kind, fence))
        {
            QueueItemImageWarmup(fence.Items.Select(item => CreateImageRequest(item, fence.ViewMode)).ToList());
            RequestSave();
        }
    }

    private void RefreshFenceMenuLabels()
    {
        FenceRenameButton.Content = "重命名";
        FenceNewButton.Content = "新建分区";
    }

    private void CloseFenceMenu(string reason = "unknown")
    {
        if (FenceMenuOverlay.Visibility == Visibility.Visible)
        {
            FenceMenuTrace.Write($"CloseFenceMenu reason={reason}");
        }

        StopContextMenuDismissHook();
        FenceMenuOverlay.Visibility = Visibility.Collapsed;
        _isFenceMenuVisible = false;
        FenceSubMenuPanel.Visibility = Visibility.Collapsed;
        FenceSubMenuItems.Children.Clear();
        _activeFenceMenuFence = null;
        _contextMenuCoordinator.Close(DesktopContextMenuKind.Fence);
        StopDesktopKeyboardSessionIfIdle();
    }

    private void CloseDesktopMenu(string reason = "unknown")
    {
        DesktopMenuOverlay.Visibility = Visibility.Collapsed;
        _isDesktopMenuVisible = false;
        _contextMenuCoordinator.Close(DesktopContextMenuKind.Desktop);
        StopContextMenuDismissHook();
        StopDesktopKeyboardSessionIfIdle();
    }

    private void CloseCoverMenu(string reason = "unknown")
    {
        CoverMenuOverlay.Visibility = Visibility.Collapsed;
        _activeCoverMenuFence = null;
        _activeCoverMenuItem = null;
        _contextMenuCoordinator.Close(DesktopContextMenuKind.Cover);
        StopContextMenuDismissHook();
    }

    private void ReplayRightClickAfterOverlayClose(System.Windows.Point position)
    {
        Dispatcher.BeginInvoke(
            () => ShowContextMenuFromPoint(position),
            DispatcherPriority.Input);
    }

    private void ShowContextMenuFromPoint(System.Windows.Point position)
    {
        var source = InputHitTest(position) as DependencyObject;
        if (source is null)
        {
            return;
        }

        if (FindAncestor<FenceItemConfig>(source) is FenceItemConfig item)
        {
            SelectItem(item);
            var screenPoint = PointToScreen(position);
            ShowFastItemMenu(item, screenPoint);

            return;
        }

        if (FindAncestor<FenceControl>(source) is FenceControl { DataContext: FenceViewModel fence })
        {
            ShowFenceMenu(fence, position);
            return;
        }

        if (DesktopMouseInteraction.ShouldOpenDesktopMenu(
            isInsideIcon: false,
            isInsideFence: false,
            isInsideMenu: IsAnyMenuElement(source),
            isDragging: _isDesktopDragSurfaceActive))
        {
            ShowDesktopMenu(position);
        }
    }

    private void ScheduleContextMenuDismissHook()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_contextMenuCoordinator.ActiveKind is
                DesktopContextMenuKind.Fence or
                DesktopContextMenuKind.Desktop or
                DesktopContextMenuKind.Cover)
            {
                StartContextMenuDismissHook();
            }
        }, DispatcherPriority.Background);
    }

    private void StartContextMenuDismissHook()
    {
        _contextMenuMouseHook?.Dispose();
        _contextMenuMouseHook = GlobalMouseDownHook.Start((x, y) =>
        {
            Dispatcher.BeginInvoke(
                () => CloseActiveMenuFromGlobalMouseDown(new System.Windows.Point(x, y)),
                DispatcherPriority.Send);
        });
    }

    private void StopContextMenuDismissHook()
    {
        _contextMenuMouseHook?.Dispose();
        _contextMenuMouseHook = null;
    }

    private void CloseActiveMenuFromGlobalMouseDown(System.Windows.Point screenPoint)
    {
        switch (_contextMenuCoordinator.ActiveKind)
        {
            case DesktopContextMenuKind.Fence when
                !IsScreenPointInsideFenceMenu(screenPoint):
                CloseFenceMenu("global mouse down");
                break;
            case DesktopContextMenuKind.Desktop when
                !IsScreenPointInsideElement(DesktopMenuPanel, screenPoint):
                CloseDesktopMenu("global mouse down");
                break;
            case DesktopContextMenuKind.Cover when
                !IsScreenPointInsideElement(CoverMenuPanel, screenPoint):
                CloseCoverMenu("global mouse down");
                break;
        }
    }

    private bool IsScreenPointInsideFenceMenu(System.Windows.Point screenPoint)
    {
        return IsScreenPointInsideElement(FenceMenuPanel, screenPoint) ||
            (FenceSubMenuPanel.Visibility == Visibility.Visible &&
                IsScreenPointInsideElement(FenceSubMenuPanel, screenPoint));
    }

    private static bool IsScreenPointInsideElement(FrameworkElement element, System.Windows.Point screenPoint)
    {
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
        {
            return false;
        }

        var topLeft = element.PointToScreen(new System.Windows.Point(0, 0));
        return screenPoint.X >= topLeft.X &&
            screenPoint.X <= topLeft.X + element.ActualWidth &&
            screenPoint.Y >= topLeft.Y &&
            screenPoint.Y <= topLeft.Y + element.ActualHeight;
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
            StartDesktopKeyboardSession();
            viewModel.SelectItem(item);
        }
    }

    private void HandleKeyboardCommand(DesktopKeyboardCommand command)
    {
        if (command == DesktopKeyboardCommand.Cancel)
        {
            HandleCancelKeyboardCommand();
            return;
        }

        if (command == DesktopKeyboardCommand.Paste)
        {
            PasteClipboardFiles();
            return;
        }

        if (DataContext is not MainViewModel viewModel ||
            viewModel.GetSelectedItem() is not { } selectedItem)
        {
            return;
        }

        switch (command)
        {
            case DesktopKeyboardCommand.Rename:
                RenameItem(selectedItem.Item);
                break;
            case DesktopKeyboardCommand.Delete:
                DeleteSelectedItem(viewModel, selectedItem.Item);
                break;
            case DesktopKeyboardCommand.Copy:
                _clipboard.SetFiles([selectedItem.Item.Path], move: false);
                break;
            case DesktopKeyboardCommand.Cut:
                _clipboard.SetFiles([selectedItem.Item.Path], move: true);
                break;
            case DesktopKeyboardCommand.Open:
                _launcher.Open(selectedItem.Item.ShellIdentity, new WindowInteropHelper(this).Handle);
                break;
        }
    }

    private void HandleCancelKeyboardCommand()
    {
        if (CoverMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseCoverMenu("cancel key");
            return;
        }

        if (DesktopMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseDesktopMenu("cancel key");
            return;
        }

        if (FenceMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseFenceMenu("cancel key");
            return;
        }

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ClearSelection();
        }

        _desktopKeyboardSessionActive = false;
        StopDesktopKeyboardSessionIfIdle();
    }

    private void DeleteSelectedItem(MainViewModel viewModel, FenceItemConfig item)
    {
        var result = ShowPrimaryMessageBox(
            $"确定要删除“{item.DisplayName}”吗？\n\n该项目会被移入回收站。",
            "删除图标",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        DesktopItemDeleteService.MoveToRecycleBin(item.Path);
        if (viewModel.RemoveItemByPath(item.Path))
        {
            RequestSave();
        }

        ScheduleDesktopSync(item.Path);
        StopDesktopKeyboardSessionIfIdle();
    }

    private void PasteClipboardFiles()
    {
        if (DataContext is not MainViewModel viewModel ||
            _clipboard.GetFiles() is not { } clipboardFiles)
        {
            return;
        }

        var targetDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var pastedPaths = DesktopFilePasteService.PasteFiles(clipboardFiles.Paths, targetDirectory, clipboardFiles.Move);
        if (pastedPaths.Count == 0)
        {
            return;
        }

        if (clipboardFiles.Move)
        {
            foreach (var sourcePath in clipboardFiles.Paths)
            {
                viewModel.RemoveItemByPath(sourcePath);
            }
        }

        var targetFence = ResolvePasteTargetFence(viewModel);
        foreach (var pastedPath in pastedPaths)
        {
            if (targetFence is not null)
            {
                targetFence.AddItem(pastedPath);
                viewModel.RemoveDesktopItemByPath(pastedPath);
            }
            else
            {
                viewModel.AddDesktopItem(pastedPath);
            }
        }

        RequestSave();
        _ = SyncDesktopItemsFromScannerAsync();
    }

    private FenceViewModel? ResolvePasteTargetFence(MainViewModel viewModel)
    {
        if (_keyboardTargetFence is not null)
        {
            return _keyboardTargetFence;
        }

        return viewModel.GetSelectedItem()?.Fence;
    }

    private void StartDesktopKeyboardSession()
    {
        _desktopKeyboardSessionActive = true;
        _keyboardHook ??= GlobalKeyboardHook.Start(OnGlobalKeyboardDown);
        _keyboardInteractionMouseHook ??= GlobalMouseDownHook.Start((x, y) =>
        {
            Dispatcher.BeginInvoke(
                () => CloseDesktopKeyboardSessionFromGlobalMouseDown(new System.Windows.Point(x, y)),
                DispatcherPriority.Send);
        });
    }

    private void StopDesktopKeyboardSessionIfIdle()
    {
        if (HasDesktopKeyboardInteraction())
        {
            return;
        }

        _keyboardHook?.Dispose();
        _keyboardHook = null;
        _keyboardInteractionMouseHook?.Dispose();
        _keyboardInteractionMouseHook = null;
    }

    private void EndDesktopKeyboardSession()
    {
        _desktopKeyboardSessionActive = false;
        _keyboardHook?.Dispose();
        _keyboardHook = null;
        _keyboardInteractionMouseHook?.Dispose();
        _keyboardInteractionMouseHook = null;
    }

    private bool OnGlobalKeyboardDown(System.Windows.Input.Key key, System.Windows.Input.ModifierKeys modifiers)
    {
        var command = DesktopKeyboardShortcuts.FromKey(key, modifiers);
        if (command == DesktopKeyboardCommand.None)
        {
            return false;
        }

        var shouldHandle = DesktopKeyboardCapturePolicy.ShouldHandleCommand(
            _desktopKeyboardSessionActive,
            _hasSelectedItem,
            _isFenceMenuVisible || _isDesktopMenuVisible,
            command);

        if (!shouldHandle)
        {
            return false;
        }

        Dispatcher.BeginInvoke(() => HandleKeyboardCommand(command), DispatcherPriority.Input);
        return true;
    }

    private bool ShouldHandleKeyboardCommand(DesktopKeyboardCommand command)
    {
        return DesktopKeyboardCapturePolicy.ShouldHandleCommand(
            _desktopKeyboardSessionActive,
            DataContext is MainViewModel viewModel && viewModel.GetSelectedItem() is not null,
            FenceMenuOverlay.Visibility == Visibility.Visible || DesktopMenuOverlay.Visibility == Visibility.Visible,
            command);
    }

    private bool HasDesktopKeyboardInteraction()
    {
        if (DesktopMenuOverlay.Visibility == Visibility.Visible)
        {
            return true;
        }

        return _desktopKeyboardSessionActive &&
            ((DataContext is MainViewModel viewModel && viewModel.GetSelectedItem() is not null) ||
                FenceMenuOverlay.Visibility == Visibility.Visible);
    }

    private void CloseDesktopKeyboardSessionFromGlobalMouseDown(System.Windows.Point screenPoint)
    {
        if (!FenceInteractionPolicy.ShouldEndKeyboardSessionForGlobalMouseDown(IsScreenPointOverMainWindow(screenPoint)))
        {
            return;
        }

        if (FenceMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseFenceMenu("keyboard session global mouse down");
        }

        if (DesktopMenuOverlay.Visibility == Visibility.Visible)
        {
            CloseDesktopMenu("keyboard session global mouse down");
        }

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ClearSelection();
        }

        _desktopKeyboardSessionActive = false;
        EndDesktopKeyboardSession();
    }

    private bool IsScreenPointOverMainWindow(System.Windows.Point screenPoint)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var hitWindow = WindowFromPoint(new NativePoint((int)Math.Round(screenPoint.X), (int)Math.Round(screenPoint.Y)));
        if (hitWindow == IntPtr.Zero)
        {
            return false;
        }

        return GetAncestor(hitWindow, GaRoot) == hwnd;
    }

    public void ScheduleDesktopSync(string changedPath)
    {
        _desktopFolderWatcher.NotifyChanged();
    }

    private async Task SyncDesktopItemsFromWatcherAsync()
    {
        await SyncDesktopItemsFromScannerAsync();
    }

    private async Task SyncDesktopItemsFromScannerAsync()
    {
        if (!await _desktopSyncGate.WaitAsync(0))
        {
            Interlocked.Exchange(ref _desktopSyncPending, 1);
            return;
        }

        try
        {
            do
            {
                Interlocked.Exchange(ref _desktopSyncPending, 0);
                var knownPaths = await Dispatcher.InvokeAsync(() =>
                    DataContext is MainViewModel viewModel
                        ? viewModel.GetKnownItemPaths()
                        : (IReadOnlyList<string>)[]);
                var result = await _desktopScanner.ScanAsync(knownPaths);
                await Dispatcher.InvokeAsync(() =>
                {
                    if (DataContext is MainViewModel viewModel && viewModel.SyncDesktopItems(result))
                    {
                        _desktopLayoutSync.ImportUnresolvedItems(
                            viewModel,
                            GetCurrentWpfDesktopLayout());
                        QueueItemImageWarmup();
                        RequestSave();
                    }
                });
            }
            while (Interlocked.Exchange(ref _desktopSyncPending, 0) == 1);
        }
        finally
        {
            _desktopSyncGate.Release();
        }
    }

    private double GetDesktopWidth()
    {
        return ActualWidth > 0 ? ActualWidth : Width;
    }

    private double GetDesktopHeight()
    {
        return ActualHeight > 0 ? ActualHeight : Height;
    }

    public void RenameItem(FenceItemConfig item)
    {
        var dialog = new RenameItemWindow(item.DisplayName);

        if (ShowDialogOnPrimary(dialog) != true)
        {
            return;
        }

        var owner = new WindowInteropHelper(this).Handle;
        var result = _shellItemCommands.Rename(item.ShellIdentity, dialog.ItemName, owner);
        if (!result.Succeeded &&
            string.Equals(result.ErrorMessage, "无法解析该 Shell 项目。", StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(item.Path))
        {
            var fallback = DesktopItemRenameService.TryRename(item.Path, dialog.ItemName);
            if (fallback.Succeeded)
            {
                result = new ShellItemCommandResult(
                    true,
                    false,
                    ShellItemIdentity.FromFileSystemPath(fallback.NewPath),
                    fallback.DisplayName,
                    null);
            }
        }

        if (!result.Succeeded)
        {
            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                ShowPrimaryMessageBox(result.ErrorMessage, "重命名", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            return;
        }

        var oldPath = item.Path;
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.UpdateItemIdentity(item, result.Identity, result.DisplayName);
        }
        else
        {
            item.ShellIdentity = result.Identity.Clone();
            item.Path = result.Identity.FileSystemPath ?? result.Identity.ParsingName;
            item.DisplayName = result.DisplayName;
        }

        RequestSave();
        ScheduleDesktopSync(oldPath);
        ScheduleDesktopSync(item.Path);
    }

    public void ShowFastItemMenu(FenceItemConfig item, System.Windows.Point screenPoint)
    {
        CloseFenceMenu("fast item menu opened");
        CloseDesktopMenu("fast item menu opened");
        CloseCoverMenu("fast item menu opened");
        CloseFastItemMenu();

        var menu = new ContextMenu();
        var labels = ShellFallbackMenuLabels.Create();
        menu.Items.Add(CreateMenuItem(labels[0], () => _launcher.Open(item.ShellIdentity, new WindowInteropHelper(this).Handle)));
        menu.Items.Add(CreateMenuItem(labels[1], () => RenameItem(item)));
        menu.Items.Add(CreateMenuItem(labels[2], () => OpenContainingFolder(item.Path)));
        menu.Items.Add(CreateMenuItem(labels[3], () => OpenProperties(item.Path)));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("更多选项", () => ShowNativeMoreOptions(item, screenPoint)));
        var position = PointFromScreen(screenPoint);
        var placement = ClampPopupToCurrentMonitor(position, 190, 136);
        menu.PlacementTarget = this;
        menu.Placement = PlacementMode.RelativePoint;
        menu.HorizontalOffset = placement.X;
        menu.VerticalOffset = placement.Y;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_fastItemMenu, menu))
            {
                _fastItemMenu = null;
                _contextMenuCoordinator.Close(DesktopContextMenuKind.FastItem);
            }
        };
        _fastItemMenu = menu;
        _contextMenuCoordinator.Show(DesktopContextMenuKind.FastItem);
        menu.IsOpen = true;
        ScheduleDesktopLayerZOrderRestore();
    }

    private void QueueItemImageWarmup()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var requests = viewModel.DesktopItems
            .Select(item => CreateImageRequest(item, null))
            .Concat(viewModel.Fences.SelectMany(fence =>
                fence.Items.Select(item => CreateImageRequest(item, fence.ViewMode))))
            .ToList();
        QueueItemImageWarmup(requests);
    }

    private void QueueItemImageWarmup(IReadOnlyList<ItemImageLoadRequest> requests)
    {
        if (requests.Count == 0 || _imageLoadCancellation.IsCancellationRequested)
        {
            return;
        }

        _ = LoadItemImagesAsync(requests, _imageLoadCancellation.Token);
    }

    private async Task LoadItemImagesAsync(
        IReadOnlyList<ItemImageLoadRequest> requests,
        CancellationToken cancellationToken)
    {
        try
        {
            await _itemImageLoadService.LoadAsync(
                requests,
                _config.Theme.LowResourceMode,
                (request, source) => Dispatcher.BeginInvoke(() =>
                {
                    if (string.Equals(request.Item.Path, request.Path, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(request.Item.CoverImagePath, request.CoverImagePath, StringComparison.OrdinalIgnoreCase))
                    {
                        request.Item.IconSource = source;
                    }
                }, DispatcherPriority.Background),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private ItemImageLoadRequest CreateImageRequest(FenceItemConfig item, string? viewMode)
    {
        var desiredPixels = viewMode is "cover-card" or "wide-card"
            ? 128
            : Math.Clamp(_config.NativeDesktopLayout.IconPixels, 16, 256);
        return new ItemImageLoadRequest(
            item,
            item.Path,
            item.CoverImagePath,
            viewMode,
            desiredPixels);
    }

    private void CloseFastItemMenu()
    {
        if (_fastItemMenu is { } menu)
        {
            _fastItemMenu = null;
            menu.IsOpen = false;
        }

        _contextMenuCoordinator.Close(DesktopContextMenuKind.FastItem);
    }

    private bool ShowNativeMoreOptions(FenceItemConfig item, System.Windows.Point screenPoint)
    {
        var position = PointFromScreen(screenPoint);
        var owner = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = true,
            Width = 1,
            Height = 1,
            Left = Left + position.X,
            Top = Top + position.Y,
            Opacity = 0.01
        };

        try
        {
            owner.Show();
            owner.Activate();
            if (!_shellContextMenu.TryShow(item.ShellIdentity, owner, screenPoint, out var action))
            {
                return false;
            }

            if (action == ShellContextMenuAction.Rename)
            {
                RenameItem(item);
            }

            return true;
        }
        finally
        {
            owner.Close();
            ScheduleDesktopSync(item.Path);
            ScheduleDesktopLayerZOrderRestore();
        }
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
            if (source == FenceMenuPanel ||
                source == FenceSubMenuPanel ||
                source == FenceSubMenuItems)
            {
                return true;
            }

            source = GetParent(source);
        }

        return false;
    }

    private bool IsDesktopMenuElement(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source == DesktopMenuPanel)
            {
                return true;
            }

            source = GetParent(source);
        }

        return false;
    }

    private bool IsCoverMenuElement(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source == CoverMenuPanel)
            {
                return true;
            }

            source = GetParent(source);
        }

        return false;
    }

    private bool IsAnyMenuElement(DependencyObject? source)
    {
        return IsFenceMenuElement(source) ||
            IsDesktopMenuElement(source) ||
            IsCoverMenuElement(source);
    }

    private static bool TryGetDraggedFenceItem(System.Windows.DragEventArgs e, out string sourceFenceId, out string sourceItemId)
    {
        sourceFenceId = e.Data.GetData(FenceDragData.SourceFenceIdFormat) as string ?? string.Empty;
        sourceItemId = e.Data.GetData(FenceDragData.SourceItemIdFormat) as string ?? string.Empty;
        return sourceFenceId.Length > 0 && sourceItemId.Length > 0;
    }

    private static bool TryGetDraggedVirtualDesktopItem(System.Windows.DragEventArgs e, out string itemId)
    {
        itemId = e.Data.GetData(FenceDragData.VirtualDesktopItemIdFormat) as string ?? string.Empty;
        return itemId.Length > 0;
    }

    private const int GaRoot = 2;

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint
    {
        public NativePoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public readonly int X;
        public readonly int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, int flags);
}
