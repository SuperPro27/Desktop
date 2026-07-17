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
    private ConfigSaveReason _pendingSaveReason = ConfigSaveReason.Automatic;
    private long? _pendingSaveExpectedRevision;
    private readonly DesktopFolderWatcher _desktopFolderWatcher;
    private readonly DesktopWindowLayer _desktopWindowLayer = new();
    private readonly PrimaryDialogPresenter _primaryDialogPresenter;
    private readonly INativeDesktopGateway _nativeDesktopGateway;
    private readonly IFenceMemberLayoutEngine _fenceMemberLayoutEngine = new FenceMemberLayoutEngine();
    private readonly IFenceMembershipController _fenceMembershipController = new NativeFenceMembershipController();
    private readonly IDesktopFenceEnhancementHost _desktopFenceEnhancementHost;
    private readonly IDesktopFenceMemberViewHost _desktopFenceMemberViewHost;
    private readonly IShellFenceDropTargetService _shellFenceDropTargetService = new ShellFenceDropTargetService();
    private readonly IShellFenceDropMembershipService _shellFenceDropMembershipService = new ShellFenceDropMembershipService();
    private readonly IFenceMemberReleaseService _fenceMemberReleaseService = new FenceMemberReleaseService();
    private readonly MonitorLayoutService _monitorLayoutService = new();
    private readonly MonitorTopologyStabilityGate _monitorTopologyStabilityGate = new();
    private readonly FenceLayoutInteractionCoordinator _fenceLayoutInteraction = new();
    private readonly DesktopFenceRuntimeCoordinator _nativeFenceRuntime = new();
    private readonly ColdStartAcceptanceRecorder _coldStartAcceptanceRecorder = ColdStartAcceptanceRecorder.CreateDefault();
    private readonly DispatcherTimer? _desktopLayerMaintenanceTimer;
    private readonly DispatcherTimer _showDesktopRecoveryTimer;
    private readonly FileLauncher _launcher = new();
    private readonly ShellContextMenuService _shellContextMenu = new();
    private readonly ShellContextMenuWarmupService _shellContextMenuWarmup;
    private readonly ContextMenuCoordinator _contextMenuCoordinator = new();
    private readonly DesktopClipboardService _clipboard = new();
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
    private GlobalMousePositionHook? _inputRoutingMouseHook;
    private GlobalKeyboardHook? _keyboardHook;
    private GlobalMouseUpHook? _nativeDesktopMouseUpHook;
    private readonly DispatcherTimer _nativeDesktopSyncTimer;
    private readonly DispatcherTimer _nativeDesktopObservationTimer;
    private ContextMenu? _fastItemMenu;
    private bool _suppressVirtualClick;
    private bool _isDesktopDragSurfaceActive;
    private bool _desktopKeyboardSessionActive;
    private bool _hasWarmedFenceMenu;
    private bool _isLayoutMode;
    private bool _nativeInitialLayoutPending = true;
    private bool _nativeMembershipSyncPending;
    private int _membershipSyncRetryCount;
    private FenceDragTransaction? _nativeFenceDrag;
    private (int X, int Y)? _nativeFenceDragEnd;
    private Dictionary<string, NativeDesktopPoint> _lastNativeDesktopPositions =
        new(StringComparer.OrdinalIgnoreCase);
    private System.DateTime _lastIconDragOverTrigger = System.DateTime.MinValue;
    private System.DateTime _lastNativeFencePreview = System.DateTime.MinValue;
    private System.DateTime _lastDesktopCompactionWarning = System.DateTime.MinValue;
    private volatile bool _hasSelectedItem;
    private volatile bool _isFenceMenuVisible;
    private volatile bool _isDesktopMenuVisible;
    private IReadOnlyList<NativeFenceMemberPlacement> _nativeMemberPlacements = [];
    private long _nativeFenceLayoutGeneration;
    private int _nativeConnectionInFlight;
    private string? _lastAppliedMonitorTopologyFingerprint;
    private DesktopFenceRuntimeState? _lastLoggedNativeRuntimeState;
    private bool _useNativeFenceMembers;
    private bool _shellProxyMemberViewApplied;
    private long _appliedMemberViewEpoch;
    private HashSet<string> _appliedShellProxyIdentities = new(StringComparer.OrdinalIgnoreCase);
    private const double FenceMenuWidth = 180;
    private const double FenceMenuHeight = 180;
    private const double FenceSubMenuWidth = 150;
    private const double FenceSubMenuItemHeight = 34;
    private const double CoverMenuWidth = 132;
    private const double CoverMenuHeight = 78;
    private const double DesktopMenuWidth = 190;
    private const double DesktopMenuHeight = 184;

    public MainWindow(MainViewModel viewModel, ConfigStore store, AppConfig config)
    {
        var desktopFenceHost = new DesktopFenceEnhancementHost();
        _desktopFenceEnhancementHost = desktopFenceHost;
        _desktopFenceMemberViewHost = desktopFenceHost;
        _nativeDesktopGateway = new EnhancementBackedNativeDesktopGateway(
            new NativeDesktopGateway(),
            _desktopFenceEnhancementHost);
        _primaryDialogPresenter = new PrimaryDialogPresenter(
            GetCurrentWpfDesktopLayout,
            () => new PrimaryDialogHostOrigin(Left, Top),
            ScheduleDesktopLayerZOrderRestore);
        _shellContextMenuWarmup = new ShellContextMenuWarmupService(_shellContextMenu);
        InitializeComponent();
        ContentRendered += OnMainContentRendered;
        DataContext = viewModel;
        _store = store;
        _config = config;
        ApplyTheme();
        _saveDebounced = new DebouncedAction(TimeSpan.FromMilliseconds(500), SavePendingConfigAsync);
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

        _nativeDesktopSyncTimer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _nativeDesktopSyncTimer.Tick += OnNativeDesktopSyncTimerTick;
        _nativeDesktopObservationTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _nativeDesktopObservationTimer.Tick += OnNativeDesktopObservationTimerTick;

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

    public void RequestSave(ConfigSaveReason reason = ConfigSaveReason.Automatic)
    {
        _pendingSaveExpectedRevision ??= _store.Revision;
        if (reason > _pendingSaveReason)
        {
            _pendingSaveReason = reason;
        }
        _saveDebounced.Trigger();
    }

    private async Task SavePendingConfigAsync()
    {
        var reason = _pendingSaveReason;
        var expectedRevision = _pendingSaveExpectedRevision;
        _pendingSaveReason = ConfigSaveReason.Automatic;
        _pendingSaveExpectedRevision = null;
        try
        {
            await _store.SaveAsync(_config, reason, expectedRevision);
            WriteLayerTrace($"Config saved: reason={reason}, revision={_store.Revision}.");
        }
        catch (ConfigSafetyException ex)
        {
            WriteLayerTrace($"Config save rejected safely: reason={reason}, revision={_store.Revision}, error={ex.Message}");
            SetMemberViewWarning("检测到异常配置变更，已阻止覆盖桌面分区。");
        }
    }

    public void NotifyFenceMembershipChanged()
    {
        RequestSave(ConfigSaveReason.UserMembershipChange);
        ScheduleNativeDesktopSync(synchronizeMembership: false);
    }

    public bool TransferFenceMember(string sourceFenceId, string itemId, string targetFenceId)
    {
        if (DataContext is not MainViewModel viewModel ||
            !viewModel.TransferFenceItem(sourceFenceId, itemId, targetFenceId))
        {
            return false;
        }

        RequestSave(ConfigSaveReason.UserMembershipChange);
        return true;
    }

    public bool IsLayoutMode => _isLayoutMode;

    public bool CanManipulateFence(FenceViewModel fence)
    {
        if (fence.Items.Count == 0 || _nativeFenceRuntime.IsReady)
        {
            return true;
        }

        SetMemberViewWarning("正在连接 Explorer 桌面，成员分区暂时不能移动或缩放。");
        return false;
    }

    public bool BeginFenceLayoutInteraction()
    {
        return _fenceLayoutInteraction.Begin();
    }

    public void EndFenceLayoutInteraction()
    {
        var completion = _fenceLayoutInteraction.Complete();
        if (!completion.WasActive)
        {
            return;
        }

        if (completion.StableTopology is { } topology)
        {
            ApplyStableDesktopLayout(topology);
        }

        if (completion.NativeSyncPending)
        {
            ScheduleNativeDesktopSync(synchronizeMembership: false);
        }
    }

    public void SetLayoutMode(bool enabled)
    {
        _isLayoutMode = enabled;
        _desktopWindowLayer.SetInputTransparent(this, !enabled, ShouldCaptureDesktopInputAtPoint);
        if (!enabled)
        {
            ScheduleNativeDesktopSync(synchronizeMembership: false);
        }
    }

    public void ApplyTheme()
    {
        ThemeStyleService.ApplyToResources(Resources, _config.Theme);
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
            _launcher.Open(GetShellTarget(item));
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
        _desktopWindowLayer.SetInteractiveRegionActive(this, isActive);
    }

    public void CompleteFenceMemberDrag(
        IFenceMemberDragSession session,
        System.Windows.DragDropEffects effect)
    {
        if (!GetCursorPos(out var cursor))
        {
            return;
        }

        var screenX = cursor.X;
        var screenY = cursor.Y;
        var isInsideFence = IsPointInsideFence(screenX, screenY);
        if (!session.ShouldReleaseToDesktop(
            dropWasHandled: effect == System.Windows.DragDropEffects.Move,
            isDesktopPoint: DesktopWindowLayer.IsDesktopSurfacePoint(screenX, screenY),
            isInsideFence: isInsideFence))
        {
            return;
        }

        var canvasPoint = PointFromScreen(new System.Windows.Point(screenX, screenY));
        var dropBounds = new FenceBounds(
            canvasPoint.X - DesktopIconWidth / 2,
            canvasPoint.Y - DesktopIconHeight / 2,
            DesktopIconWidth,
            DesktopIconHeight);
        if (MoveFenceMemberToNativeDesktop(
            session.SourceFenceId,
            session.SourceItemId,
            dropBounds))
        {
            RequestSave();
        }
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
        FenceSnapState? snapState = null,
        bool forceNative = false)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return false;
        }

        var changed = viewModel.PreviewFenceBounds(
                fence,
                bounds.X,
                bounds.Y,
                bounds.Width,
                bounds.Height,
                GetDesktopWidth(),
                GetDesktopHeight(),
                snapMode,
                snapState);
        if (!changed)
        {
            return false;
        }

        return true;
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
            RequestSave(ConfigSaveReason.UserFenceLayout);
            ScheduleNativeDesktopSync(synchronizeMembership: false);
        }

        return changed;
    }

    public void CancelFenceBounds(FenceViewModel fence, FenceBounds initialBounds)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.RestoreFencePreview(fence, initialBounds);
        }
    }

    public bool RemoveFence(FenceViewModel fence)
    {
        var config = _config.Fences.FirstOrDefault(candidate => candidate.Id == fence.Id);
        if (config is null || DataContext is not MainViewModel viewModel)
        {
            return false;
        }

        var removedIdentities = config.Items
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .Where(identity => identity.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var previousIdentities = _config.Fences
            .SelectMany(candidate => candidate.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .Where(identity => identity.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var remainingIdentities = previousIdentities
            .Where(identity => !removedIdentities.Contains(identity))
            .ToList();
        var restorePositions = config.Items
            .Where(item => item.LastUnfencedX is not null && item.LastUnfencedY is not null)
            .ToDictionary(
                NativeDesktopFenceLayoutService.ResolveIdentity,
                item => new NativeDesktopPoint(item.LastUnfencedX!.Value, item.LastUnfencedY!.Value),
                StringComparer.OrdinalIgnoreCase);
        if (removedIdentities.Count > 0)
        {
            var restoreResult = _desktopFenceMemberViewHost.ApplyMembers(
                new DesktopFenceMemberViewState(
                    Interlocked.Increment(ref _nativeFenceLayoutGeneration),
                    remainingIdentities));
            if (!restoreResult.Succeeded)
            {
                _shellProxyMemberViewApplied = false;
                SetNativeMemberPresentation(true);
                SetMemberViewWarning(restoreResult.Error ?? "删除分区前恢复成员失败。");
                WriteLayerTrace($"Fence deletion cancelled: {restoreResult.Error}");
                return false;
            }
        }

        if (restorePositions.Count > 0 && !_nativeDesktopGateway.TryPositionItems(restorePositions))
        {
            var rollbackResult = _desktopFenceMemberViewHost.ApplyMembers(
                new DesktopFenceMemberViewState(
                    Interlocked.Increment(ref _nativeFenceLayoutGeneration),
                    previousIdentities));
            if (!rollbackResult.Succeeded)
            {
                _shellProxyMemberViewApplied = false;
                SetNativeMemberPresentation(true);
                SetMemberViewWarning(rollbackResult.Error ?? "删除分区回滚失败，已恢复原生图标。");
            }
            WriteLayerTrace($"Fence deletion cancelled: {_nativeDesktopGateway.LastError}");
            return false;
        }

        viewModel.RemoveFence(fence);
        _shellProxyMemberViewApplied = true;
        _appliedShellProxyIdentities = remainingIdentities.ToHashSet(StringComparer.OrdinalIgnoreCase);
        RequestSave(ConfigSaveReason.UserDeleteFence);
        return true;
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
        return _primaryDialogPresenter.ShowModal(dialog);
    }

    public void ShowWindowOnPrimary(Window window)
    {
        _primaryDialogPresenter.ShowModeless(window);
    }

    public MessageBoxResult ShowPrimaryMessageBox(
        string message,
        string caption,
        MessageBoxButton buttons,
        MessageBoxImage icon,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        return _primaryDialogPresenter.ShowMessageBox(
            message,
            caption,
            buttons,
            icon,
            defaultResult);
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
        var menu = DesktopMenuModel.Create(_config.HideNativeDesktopIcons, _config.StartWithWindows);
        DesktopNewFenceButton.Content = menu.Items.Single(item => item.Kind == DesktopMenuItemKind.NewFence).Label;
        DesktopRefreshButton.Content = menu.Items.Single(item => item.Kind == DesktopMenuItemKind.RefreshDesktop).Label;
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
        ShowFastItemMenu(item, screenPoint);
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
            changed = MoveFenceMemberToNativeDesktop(sourceFenceId, sourceItemId, dropBounds);
        }

        if (changed)
        {
            RequestSave();
        }

        e.Handled = true;
    }

    private bool MoveFenceMemberToNativeDesktop(
        string sourceFenceId,
        string sourceItemId,
        FenceBounds dropBounds)
    {
        var sourceFence = _config.Fences.FirstOrDefault(fence => fence.Id == sourceFenceId);
        var item = sourceFence?.Items.FirstOrDefault(candidate => candidate.Id == sourceItemId);
        if (sourceFence is null || item is null ||
            !_nativeDesktopGateway.TryGetSnapshot(out var snapshot))
        {
            return false;
        }

        var identity = NativeDesktopFenceLayoutService.ResolveIdentity(item);
        if (identity.Length == 0)
        {
            return false;
        }

        var desktopLayout = GetCurrentWpfDesktopLayout();
        var screenPoint = DesktopCoordinateMapper.CanvasToScreenPixels(
            dropBounds.X + dropBounds.Width / 2,
            dropBounds.Y + dropBounds.Height / 2,
            desktopLayout);
        var target = new NativeDesktopPoint(
            (int)Math.Round(screenPoint.X - snapshot.ViewOriginScreen.X - snapshot.Spacing.X / 2d),
            (int)Math.Round(screenPoint.Y - snapshot.ViewOriginScreen.Y - Math.Min(snapshot.Spacing.X, snapshot.Spacing.Y) / 2d));
        if (!_fenceMemberReleaseService.TryRelease(
            _config,
            sourceFenceId,
            sourceItemId,
            target,
            _desktopFenceMemberViewHost,
            out var error))
        {
            WriteLayerTrace($"Native fence member restore skipped: {error}");
            return false;
        }

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.RefreshFenceItemsFromConfig();
        }

        _shellProxyMemberViewApplied = true;
        _appliedShellProxyIdentities = _config.Fences
            .SelectMany(fence => fence.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .Where(candidate => candidate.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return true;
    }

    private FenceBounds GetDesktopIconDropBounds(System.Windows.DragEventArgs e)
    {
        var position = e.GetPosition(this);
        return new FenceBounds(
            position.X - DesktopIconWidth / 2,
            position.Y - DesktopIconHeight / 2,
            DesktopIconWidth,
            DesktopIconHeight);
    }

    protected override void OnClosed(EventArgs e)
    {
        ContentRendered -= OnMainContentRendered;
        SourceInitialized -= OnSourceInitialized;
        StateChanged -= OnWindowStateChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _desktopLayerMaintenanceTimer?.Stop();
        _showDesktopRecoveryTimer.Stop();
        _showDesktopRecoveryTimer.Tick -= OnShowDesktopRecoveryTimerTick;
        _contextMenuMouseHook?.Dispose();
        _keyboardInteractionMouseHook?.Dispose();
        _inputRoutingMouseHook?.Dispose();
        _keyboardHook?.Dispose();
        _nativeDesktopMouseUpHook?.Dispose();
        _shellFenceDropTargetService.Dispose();
        _desktopFenceMemberViewHost.RestoreAll();
        _desktopFenceEnhancementHost.Dispose();
        _nativeDesktopSyncTimer.Stop();
        _nativeDesktopSyncTimer.Tick -= OnNativeDesktopSyncTimerTick;
        _nativeDesktopObservationTimer.Stop();
        _nativeDesktopObservationTimer.Tick -= OnNativeDesktopObservationTimerTick;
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
            _nativeDesktopObservationTimer.Interval = TimeSpan.FromMilliseconds(250);
            ObserveStableMonitorTopology();
        }, DispatcherPriority.Send);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var bounds = ApplyCurrentDesktopLayout();
        if (!_desktopWindowLayer.AttachToDesktop(this, bounds))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
        }
        else
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
        }
        SetLayoutMode(false);
        _inputRoutingMouseHook = GlobalMousePositionHook.Start((x, y) =>
        {
            _desktopWindowLayer.SetInteractiveRegionActive(
                this,
                ShouldCaptureDesktopInputAtPoint(x, y));
        });
        WriteLayerTrace($"Desktop input routing hook installed={_inputRoutingMouseHook.IsInstalled}.");
        _nativeDesktopMouseUpHook = GlobalMouseUpHook.Start(
            (x, y) => Dispatcher.BeginInvoke(
                () => BeginNativeFenceDrag(x, y),
                DispatcherPriority.Input),
            (x, y) => Dispatcher.BeginInvoke(
                ActivateShellFenceDropTargets,
                DispatcherPriority.Input),
            (x, y) => Dispatcher.BeginInvoke(() =>
            {
                CompleteNativeFenceDrag(x, y);
                DeactivateShellFenceDropTargetsAfterRelease();
            }, DispatcherPriority.Normal));
        WriteLayerTrace($"Native mouse hook installed={_nativeDesktopMouseUpHook.IsInstalled}.");
        SetNativeMemberPresentation(!string.Equals(
            _config.NativeFenceEnhancementMode,
            "off",
            StringComparison.OrdinalIgnoreCase));
        SetMemberViewWarning("正在连接 Explorer 桌面…");
        ObserveNativeFenceRuntime();
        BeginNativeFenceRuntimeConnection();
        ScheduleNativeDesktopSync(synchronizeMembership: false);
        _nativeDesktopObservationTimer.Start();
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
        if (_fenceLayoutInteraction.IsActive)
        {
            return new DesktopWindowBounds(Left, Top, Width, Height);
        }

        var bounds = DesktopWindowBounds.FromLayout(layout);
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;

        if (DataContext is MainViewModel viewModel)
        {
            _ = viewModel.ApplyDesktopLayout(layout, persistTopology: false);
        }
        return bounds;
    }

    private void ObserveStableMonitorTopology()
    {
        var layout = GetCurrentWpfDesktopLayout();
        if (!_monitorTopologyStabilityGate.Observe(layout))
        {
            return;
        }

        var fingerprint = MonitorTopologyStabilityGate.CreateFingerprint(layout);
        if (string.Equals(
            fingerprint,
            _lastAppliedMonitorTopologyFingerprint,
            StringComparison.Ordinal))
        {
            return;
        }

        if (_fenceLayoutInteraction.DeferStableTopology(layout))
        {
            return;
        }

        ApplyStableDesktopLayout(layout);
    }

    private void ApplyStableDesktopLayout(DesktopLayout layout)
    {
        var fingerprint = MonitorTopologyStabilityGate.CreateFingerprint(layout);
        if (string.Equals(
            fingerprint,
            _lastAppliedMonitorTopologyFingerprint,
            StringComparison.Ordinal))
        {
            return;
        }

        var bounds = DesktopWindowBounds.FromLayout(layout);
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;
        if (DataContext is MainViewModel viewModel && viewModel.ApplyStableMonitorTopology(layout))
        {
            RequestSave(ConfigSaveReason.MonitorTopology);
        }

        _lastAppliedMonitorTopologyFingerprint = fingerprint;
        ClearSnapGuides();
        if (!_desktopWindowLayer.ReattachIfNeeded(this, bounds))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
        }

        _nativeInitialLayoutPending = true;
        ScheduleNativeDesktopSync(synchronizeMembership: false);
    }

    private DesktopLayout GetCurrentWpfDesktopLayout()
    {
        return _monitorLayoutService.GetCurrentLayout();
    }

    private bool? ShowOpenFileDialogOnPrimary(Microsoft.Win32.OpenFileDialog dialog)
    {
        return _primaryDialogPresenter.ShowOpenFileDialog(dialog);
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

    private void OnMainContentRendered(object? sender, EventArgs e)
    {
        var bounds = DesktopWindowBounds.FromLayout(GetCurrentWpfDesktopLayout());
        if (!_desktopWindowLayer.AttachToDesktop(this, bounds))
        {
            WriteLayerTrace(_desktopWindowLayer.LastStatus);
        }

        QueueItemImageWarmup();
    }

    private bool IsFenceChromePoint(int screenX, int screenY)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return false;
        }

        var canvasPoint = PointFromScreen(new System.Windows.Point(screenX, screenY));
        if (NativeFenceChromeHitTest.IsInteractivePoint(
            viewModel.Fences.Select(fence => new FenceBounds(
                fence.CanvasX,
                fence.CanvasY,
                fence.Width,
                fence.Height)),
            canvasPoint.X,
            canvasPoint.Y))
        {
            return true;
        }

        return viewModel.Fences.Any(fence =>
            canvasPoint.X >= fence.CanvasX &&
            canvasPoint.X <= fence.CanvasX + fence.Width &&
            canvasPoint.Y >= fence.CanvasY + 36 &&
            canvasPoint.Y <= fence.CanvasY + fence.Height);
    }

    private bool IsFenceHeaderOrResizeHandlePoint(int screenX, int screenY)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return false;
        }

        var canvasPoint = PointFromScreen(new System.Windows.Point(screenX, screenY));
        return NativeFenceChromeHitTest.IsInteractivePoint(
            viewModel.Fences.Select(fence => new FenceBounds(
                fence.CanvasX,
                fence.CanvasY,
                fence.Width,
                fence.Height)),
            canvasPoint.X,
            canvasPoint.Y);
    }

    private bool IsPointInsideFence(int screenX, int screenY)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return false;
        }

        var canvasPoint = PointFromScreen(new System.Windows.Point(screenX, screenY));
        return viewModel.Fences.Any(fence =>
            canvasPoint.X >= fence.CanvasX &&
            canvasPoint.X <= fence.CanvasX + fence.Width &&
            canvasPoint.Y >= fence.CanvasY &&
            canvasPoint.Y <= fence.CanvasY + fence.Height);
    }

    private bool ShouldCaptureDesktopInputAtPoint(int screenX, int screenY)
    {
        if (_isLayoutMode || _isDesktopDragSurfaceActive || _isFenceMenuVisible ||
            _isDesktopMenuVisible || CoverMenuOverlay.Visibility == Visibility.Visible)
        {
            return true;
        }

        if (_useNativeFenceMembers && _nativeMemberPlacements.Count == 0)
        {
            return IsFenceHeaderOrResizeHandlePoint(screenX, screenY);
        }

        return !IsNativeMemberSlotPoint(screenX, screenY) && IsFenceChromePoint(screenX, screenY);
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
            mainViewModel.AddFence();
            RequestSave();
        }
    }

    private async void OnDesktopMenuRefreshClick(object sender, RoutedEventArgs e)
    {
        CloseDesktopMenu("refresh command");
        await SyncDesktopItemsFromScannerAsync();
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
            RequestSave();
            ScheduleNativeDesktopSync(synchronizeMembership: false);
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
                _launcher.Open(GetShellTarget(selectedItem.Item));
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

    private Task SyncDesktopItemsFromWatcherAsync()
    {
        Dispatcher.BeginInvoke(
            () => ScheduleNativeDesktopSync(synchronizeMembership: false),
            DispatcherPriority.Normal);
        return Task.CompletedTask;
    }

    private Task SyncDesktopItemsFromScannerAsync()
    {
        ScheduleNativeDesktopSync(synchronizeMembership: false);
        return Task.CompletedTask;
    }

    private void ScheduleNativeDesktopSync(bool synchronizeMembership)
    {
        if (synchronizeMembership)
        {
            _nativeMembershipSyncPending = true;
            _membershipSyncRetryCount = 3;
        }

        if (_fenceLayoutInteraction.DeferNativeSync())
        {
            _nativeDesktopSyncTimer.Stop();
            return;
        }

        _nativeDesktopSyncTimer.Stop();
        _nativeDesktopSyncTimer.Start();
    }

    private void OnNativeDesktopObservationTimerTick(object? sender, EventArgs e)
    {
        ObserveStableMonitorTopology();
        ObserveNativeFenceRuntime();

        if (_shellProxyMemberViewApplied && !_desktopFenceMemberViewHost.Heartbeat())
        {
            _nativeFenceRuntime.MarkDisconnected();
            _shellProxyMemberViewApplied = false;
            _appliedMemberViewEpoch = 0;
            _appliedShellProxyIdentities.Clear();
            FailOpenNativeFenceOnce(
                _desktopFenceMemberViewHost.LastError ?? "Explorer 成员视图心跳失败，正在恢复连接…");
            TraceNativeRuntimeState();
        }
        else if (_shellProxyMemberViewApplied)
        {
            var memberViewStatus = _desktopFenceMemberViewHost.MemberViewStatus;
            if (memberViewStatus.Kind == NativeMemberViewStatusKind.Reconciling)
            {
                _nativeFenceRuntime.MarkReconciling();
                SetMemberViewWarning("正在同步 Explorer 成员视图…");
            }
            else if (memberViewStatus.Kind == NativeMemberViewStatusKind.Ready)
            {
                _appliedMemberViewEpoch = memberViewStatus.ViewEpoch;
                _nativeFenceRuntime.CompleteReconcile(true);
                SetMemberViewWarning(null);
            }
            else if (memberViewStatus.Kind == NativeMemberViewStatusKind.Legacy)
            {
                _appliedMemberViewEpoch = 0;
                _nativeFenceRuntime.CompleteReconcile(true);
                SetMemberViewWarning("正在以兼容模式接管分区成员；重启 Explorer 后将启用刷新排他保护。");
            }
        }

        BeginNativeFenceRuntimeConnection();
        if (_desktopFenceMemberViewHost.IsActive &&
            !_shellProxyMemberViewApplied &&
            _nativeFenceRuntime.TryBeginApply() &&
            !_nativeDesktopSyncTimer.IsEnabled &&
            !_nativeMembershipSyncPending)
        {
            ScheduleNativeDesktopSync(synchronizeMembership: false);
        }
        _nativeDesktopObservationTimer.Interval = _shellProxyMemberViewApplied
            ? TimeSpan.FromMilliseconds(250)
            : _nativeFenceRuntime.IsReady
            ? TimeSpan.FromSeconds(2)
            : TimeSpan.FromMilliseconds(250);
    }

    private void ObserveNativeFenceRuntime()
    {
        var explorerInstanceId = GetExplorerInstanceId();
        string? fingerprint = null;
        if (_nativeDesktopGateway.TryGetSnapshot(out var snapshot))
        {
            fingerprint = string.Join(
                "|",
                snapshot.Items
                    .Select(item => NativeDesktopIdentity.Normalize(item.ShellIdentity))
                    .Where(identity => identity.Length > 0)
                    .OrderBy(identity => identity, StringComparer.OrdinalIgnoreCase));
        }

        var explorerChanged = _nativeFenceRuntime.ObserveExplorer(explorerInstanceId, fingerprint);
        if (explorerChanged)
        {
            _shellProxyMemberViewApplied = false;
            _appliedMemberViewEpoch = 0;
            _appliedShellProxyIdentities.Clear();
            SetNativeMemberPresentation(true);
            SetMemberViewWarning("正在连接 Explorer 桌面…");
        }

        TraceNativeRuntimeState();
    }

    private void BeginNativeFenceRuntimeConnection()
    {
        if (string.Equals(_config.NativeFenceEnhancementMode, "off", StringComparison.OrdinalIgnoreCase) ||
            !_nativeFenceRuntime.TryBeginConnect() ||
            Interlocked.CompareExchange(ref _nativeConnectionInFlight, 1, 0) != 0)
        {
            return;
        }

        SetMemberViewWarning("正在连接 Explorer 桌面…");
        TraceNativeRuntimeState();
        _ = Task.Run(() => _desktopFenceEnhancementHost.Start(_config.NativeFenceEnhancementMode))
            .ContinueWith(task => Dispatcher.BeginInvoke(() =>
            {
                Interlocked.Exchange(ref _nativeConnectionInFlight, 0);
                var connected = task.Status == TaskStatus.RanToCompletion && task.Result;
                _nativeFenceRuntime.CompleteConnect(connected);
                if (connected)
                {
                    SetMemberViewWarning("正在恢复分区成员…");
                    ScheduleNativeDesktopSync(synchronizeMembership: false);
                }
                else
                {
                    SetNativeMemberPresentation(true);
                    SetMemberViewWarning(_desktopFenceEnhancementHost.LastError ?? "Explorer 桌面连接失败，正在重试…");
                }

                TraceNativeRuntimeState();
            }, DispatcherPriority.Background));
    }

    private void FailOpenNativeFenceOnce(string warning)
    {
        _appliedMemberViewEpoch = 0;
        SetNativeMemberPresentation(true);
        SetMemberViewWarning(warning);
        if (!_nativeFenceRuntime.TryBeginFailOpenRestore())
        {
            return;
        }

        _desktopFenceMemberViewHost.RestoreAll();
        WriteLayerTrace($"Native fence fail-open restore issued: explorer={_nativeFenceRuntime.ExplorerInstanceId}.");
    }

    private void TraceNativeRuntimeState()
    {
        _coldStartAcceptanceRecorder.CompleteIfReady(
            _nativeFenceRuntime,
            _config.Fences.Count,
            _config.Fences.Sum(fence => fence.Items.Count));
        if (_lastLoggedNativeRuntimeState == _nativeFenceRuntime.State)
        {
            return;
        }

        _lastLoggedNativeRuntimeState = _nativeFenceRuntime.State;
        WriteLayerTrace(
            $"Native fence runtime: state={_nativeFenceRuntime.State}, explorer={_nativeFenceRuntime.ExplorerInstanceId}, " +
            $"failures={_nativeFenceRuntime.FailureCount}, revision={_store.Revision}.");
    }

    private static long GetExplorerInstanceId()
    {
        using var current = Process.GetCurrentProcess();
        var processes = Process.GetProcessesByName("explorer");
        try
        {
            return processes
                .Where(process => process.SessionId == current.SessionId)
                .Select(process => (long)process.Id)
                .DefaultIfEmpty(0)
                .Max();
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private void BeginNativeFenceDrag(int x, int y)
    {
        _nativeFenceDrag = null;
        _nativeFenceDragEnd = null;
        if (!_nativeFenceRuntime.IsReady || _isLayoutMode ||
            (IsFenceChromePoint(x, y) && !IsNativeMemberSlotPoint(x, y)) ||
            !_nativeDesktopGateway.TryGetSnapshot(out var snapshot))
        {
            return;
        }

        _nativeFenceDrag = _fenceMembershipController.BeginDrag(_config, snapshot, x, y);
        if (_nativeFenceDrag is { } drag)
        {
            WriteLayerTrace($"Native fence drag began: identity={drag.Identity}, fence={drag.OriginalFenceId ?? "desktop"}.");
        }
    }

    private void ActivateShellFenceDropTargets()
    {
        if (!_nativeFenceRuntime.IsReady || _nativeFenceDrag is null || _isLayoutMode)
        {
            return;
        }

        var desktopLayout = GetCurrentWpfDesktopLayout();
        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        var headerHeight = 36 * scale;
        var targets = _config.Fences.Select(fence =>
        {
            var canvasBounds = MonitorLayoutService.ToCanvasBounds(fence, desktopLayout);
            var topLeft = DesktopCoordinateMapper.CanvasToScreenPixels(
                canvasBounds.X,
                canvasBounds.Y,
                desktopLayout);
            return new ShellFenceDropBounds(
                fence.Id,
                (int)Math.Round(topLeft.X),
                (int)Math.Round(topLeft.Y + headerHeight),
                Math.Max(1, (int)Math.Round(canvasBounds.Width * scale)),
                Math.Max(1, (int)Math.Round(canvasBounds.Height * scale - headerHeight)));
        }).ToList();

        if (_shellFenceDropTargetService.Activate(targets, OnShellFenceDropReceived))
        {
            WriteLayerTrace($"Shell fence drop targets activated: count={targets.Count}.");
        }
        else if (!string.IsNullOrWhiteSpace(_shellFenceDropTargetService.LastError))
        {
            WriteLayerTrace(_shellFenceDropTargetService.LastError);
        }
    }

    private bool OnShellFenceDropReceived(ShellFenceDropResult result)
    {
        if (!_nativeFenceRuntime.IsReady)
        {
            WriteLayerTrace("Shell fence drop rejected: native runtime is not ready.");
            SetMemberViewWarning("正在连接 Explorer 桌面，暂时不能把图标加入分区。");
            return false;
        }

        if (!_nativeDesktopGateway.TryGetSnapshot(out var snapshot))
        {
            WriteLayerTrace($"Shell fence drop rejected: {_nativeDesktopGateway.LastError}");
            return false;
        }

        var previousMemberIdentities = _config.Fences
            .SelectMany(fence => fence.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .Where(identity => identity.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var droppedIdentities = result.ShellIdentities
            .Select(NativeDesktopIdentity.Normalize)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var vacatedPositions = snapshot.Items
            .Where(item =>
                droppedIdentities.Contains(NativeDesktopIdentity.Normalize(item.ShellIdentity)) &&
                !previousMemberIdentities.Contains(NativeDesktopIdentity.Normalize(item.ShellIdentity)))
            .Select(item => item.Position)
            .ToList();

        var committed = _shellFenceDropMembershipService.TryCommit(
            _config,
            result,
            snapshot,
            GetCurrentWpfDesktopLayout(),
            _nativeDesktopGateway,
            _fenceMemberLayoutEngine,
            out var membershipCommit,
            out var error);
        if (committed)
        {
            var desktopLayout = GetCurrentWpfDesktopLayout();
            var layout = _fenceMemberLayoutEngine.CreateLayout(_config, snapshot, desktopLayout);
            var loosePositions = StableDesktopCompactionService.CreateMoves(
                _config,
                snapshot,
                desktopLayout,
                vacatedPositions);
            layout = layout with { LoosePositions = loosePositions };
            if (!ApplyNativeFenceLayout(layout, snapshot, desktopLayout))
            {
                membershipCommit?.Revert();
                if (DataContext is MainViewModel rollbackViewModel)
                {
                    rollbackViewModel.RefreshFenceItemsFromConfig();
                }

                var rollbackLayout = _fenceMemberLayoutEngine.CreateLayout(_config, snapshot, desktopLayout);
                _ = ApplyNativeFenceLayout(rollbackLayout, snapshot, desktopLayout);
                WriteLayerTrace("Shell fence drop rolled back because Explorer did not confirm the native layout.");
                Dispatcher.BeginInvoke(
                    () => _shellFenceDropTargetService.Deactivate(),
                    DispatcherPriority.ContextIdle);
                return false;
            }

            if (DataContext is MainViewModel viewModel)
            {
                viewModel.RefreshFenceItemsFromConfig();
            }

            QueueItemImageWarmup();
            RequestSave(ConfigSaveReason.UserMembershipChange);
            ScheduleNativeDesktopSync(synchronizeMembership: false);
            WriteLayerTrace(
                $"Shell fence drop committed: fence={result.FenceId}, items={result.ShellIdentities.Count}, " +
                $"x={result.ScreenX}, y={result.ScreenY}.");
        }
        else
        {
            WriteLayerTrace($"Shell fence drop rejected: {error}");
        }

        Dispatcher.BeginInvoke(
            () => _shellFenceDropTargetService.Deactivate(),
            DispatcherPriority.ContextIdle);
        return committed;
    }

    private async void DeactivateShellFenceDropTargetsAfterRelease()
    {
        await Task.Delay(300);
        _shellFenceDropTargetService.Deactivate();
    }

    private void CancelNativeFenceDrag()
    {
        _fenceMembershipController.Cancel();
        _nativeFenceDrag = null;
        _nativeFenceDragEnd = null;
        _nativeMembershipSyncPending = false;
        _membershipSyncRetryCount = 0;
    }

    private void CompleteNativeFenceDrag(int x, int y)
    {
        if (_nativeFenceDrag is null || _isLayoutMode || IsFenceChromePoint(x, y))
        {
            _fenceMembershipController.Cancel();
            _nativeFenceDrag = null;
            _nativeFenceDragEnd = null;
            return;
        }

        _nativeFenceDragEnd = (x, y);
        WriteLayerTrace($"Native fence drag released: identity={_nativeFenceDrag.Identity}, x={x}, y={y}.");
        ScheduleNativeDesktopSync(synchronizeMembership: true);
    }

    private void OnNativeDesktopSyncTimerTick(object? sender, EventArgs e)
    {
        if (_fenceLayoutInteraction.DeferNativeSync())
        {
            _nativeDesktopSyncTimer.Stop();
            return;
        }

        try
        {
            SynchronizeNativeDesktop();
        }
        catch (Exception ex)
        {
            _nativeMembershipSyncPending = false;
            _membershipSyncRetryCount = 0;
            _nativeFenceDrag = null;
            _nativeFenceDragEnd = null;
            _nativeDesktopSyncTimer.Stop();
            _nativeDesktopSyncTimer.Interval = TimeSpan.FromMilliseconds(350);
            WriteLayerTrace($"Native desktop sync failed safely: {ex.Message}");
        }
    }

    private void SynchronizeNativeDesktop()
    {
        _nativeDesktopSyncTimer.Stop();
        var hasSnapshot = _nativeDesktopGateway.TryGetSnapshot(out var snapshot);
        if (!hasSnapshot)
        {
            WriteLayerTrace($"Native desktop sync skipped: {_nativeDesktopGateway.LastError}");
            return;
        }

        var desktopLayout = GetCurrentWpfDesktopLayout();
        var changed = NativeDesktopFenceLayoutService.MigrateShellIdentities(_config, snapshot);
        FenceMembershipChange? membershipChange = null;
        FenceDragTransaction? completedDrag = null;
        if (!_nativeInitialLayoutPending &&
            _nativeMembershipSyncPending &&
            _nativeFenceDrag is { } drag &&
            _nativeFenceDragEnd is { } end)
        {
            var current = snapshot.Items.FirstOrDefault(item => string.Equals(
                NativeDesktopIdentity.Normalize(item.ShellIdentity),
                drag.Identity,
                StringComparison.OrdinalIgnoreCase));
            if (current is not null && current.Position == drag.StartPosition && _membershipSyncRetryCount > 0)
            {
                _membershipSyncRetryCount--;
                _nativeDesktopSyncTimer.Interval = TimeSpan.FromMilliseconds(400);
                _nativeDesktopSyncTimer.Start();
                return;
            }

            membershipChange = _fenceMembershipController.CompleteDrag(
                _config,
                drag,
                snapshot,
                desktopLayout,
                end.X,
                end.Y);
            membershipChange?.Apply();
            completedDrag = drag;
            WriteLayerTrace($"Native fence drag committed: identity={drag.Identity}, changed={membershipChange?.HasChanges == true}.");
        }

        _nativeMembershipSyncPending = false;
        _membershipSyncRetryCount = 0;
        _nativeFenceDrag = null;
        _nativeFenceDragEnd = null;
        var layout = _fenceMemberLayoutEngine.CreateLayout(_config, snapshot, desktopLayout);
        if (membershipChange?.HasChanges == true &&
            completedDrag is { OriginalFenceId: null } joinedDrag &&
            _config.Fences.Any(fence => fence.Items.Any(item => string.Equals(
                NativeDesktopFenceLayoutService.ResolveIdentity(item),
                joinedDrag.Identity,
                StringComparison.OrdinalIgnoreCase))))
        {
            var loosePositions = StableDesktopCompactionService.CreateMoves(
                _config,
                snapshot,
                desktopLayout,
                [joinedDrag.StartPosition]);
            layout = layout with { LoosePositions = loosePositions };
        }
        ApplyNativeFenceLayout(layout, snapshot, desktopLayout);

        _nativeInitialLayoutPending = false;
        changed |= membershipChange?.HasChanges == true;
        if (membershipChange?.HasChanges == true && DataContext is MainViewModel viewModel)
        {
            viewModel.RefreshFenceItemsFromConfig();
        }

        RememberNativeDesktopPositions(snapshot, layout.Positions);

        if (layout.OverflowByFence.Count > 0)
        {
            var overflow = string.Join(", ", layout.OverflowByFence.Select(pair => $"{pair.Key}={pair.Value}"));
            WriteLayerTrace($"Native desktop fence overflow: {overflow}");
        }

        if (changed)
        {
            RequestSave(membershipChange?.HasChanges == true
                ? ConfigSaveReason.UserMembershipChange
                : ConfigSaveReason.Automatic);
        }

        _nativeDesktopSyncTimer.Interval = TimeSpan.FromMilliseconds(350);
    }

    private bool ApplyNativeFenceLayout(
        NativeDesktopFenceLayoutResult layout,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout)
    {
        // shell-proxy 模式下 Explorer 只保留松散桌面项目，成员由 WPF 分区承载。
        SetNativeMemberPresentation(true);
        if (!_desktopFenceMemberViewHost.IsActive || !_nativeFenceRuntime.TryBeginApply())
        {
            _nativeMemberPlacements = [];
            ClearNativeMemberHoles();
            _shellProxyMemberViewApplied = false;
            _appliedMemberViewEpoch = 0;
            _appliedShellProxyIdentities.Clear();
            SetMemberViewWarning("正在连接 Explorer 桌面…");
            return false;
        }

        var identities = _config.Fences
            .SelectMany(fence => fence.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .Where(identity => identity.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        // 成员在 Shell 模型中保留并停放到不可见区域。若刷新或排序把它们
        // 带回任一显示器，就把这些位置视为新空位并再次压缩松散图标。
        var vacatedPositions = StableDesktopCompactionService.FindVisibleMemberPositions(
            _config,
            snapshot,
            desktopLayout);
        var loosePositions = layout.EffectiveLoosePositions.Count > 0
            ? layout.EffectiveLoosePositions
            : StableDesktopCompactionService.CreateMoves(
                _config,
                snapshot,
                desktopLayout,
                vacatedPositions);
        if (_shellProxyMemberViewApplied &&
            _appliedShellProxyIdentities.SetEquals(identities) &&
            loosePositions.Count == 0 &&
            _desktopFenceMemberViewHost.MemberViewStatus.Kind == NativeMemberViewStatusKind.Ready &&
            _desktopFenceMemberViewHost.MemberViewStatus.ViewEpoch == _appliedMemberViewEpoch)
        {
            _nativeFenceRuntime.CompleteApply(true);
            SetNativeMemberPresentation(false);
            SetMemberViewWarning(null);
            TraceNativeRuntimeState();
            return true;
        }

        var generation = Interlocked.Increment(ref _nativeFenceLayoutGeneration);
        var result = _desktopFenceMemberViewHost.ApplyMembers(
            new DesktopFenceMemberViewState(generation, identities));
        if (!result.Succeeded)
        {
            _nativeFenceRuntime.CompleteApply(false);
            _nativeMemberPlacements = [];
            ClearNativeMemberHoles();
            _shellProxyMemberViewApplied = false;
            _appliedMemberViewEpoch = 0;
            _appliedShellProxyIdentities.Clear();
            FailOpenNativeFenceOnce(result.Error ?? "Explorer 未确认完整成员集合，正在恢复连接…");
            WriteLayerTrace(
                $"Shell proxy member transaction failed ({_nativeFenceRuntime.FailureCount}/3): {result.Error}");
            TraceNativeRuntimeState();
            return false;
        }

        if (loosePositions.Count > 0 &&
            !_nativeDesktopGateway.TryPositionItems(loosePositions))
        {
            var now = System.DateTime.UtcNow;
            if ((now - _lastDesktopCompactionWarning).TotalMinutes >= 1)
            {
                _lastDesktopCompactionWarning = now;
                WriteLayerTrace($"Desktop compaction skipped without rolling back members: {_nativeDesktopGateway.LastError}");
            }
        }

        _nativeFenceRuntime.CompleteApply(true);
        _nativeMemberPlacements = [];
        ClearNativeMemberHoles();
        _shellProxyMemberViewApplied = true;
        _appliedMemberViewEpoch = result.ViewEpoch;
        _appliedShellProxyIdentities = identities.ToHashSet(StringComparer.OrdinalIgnoreCase);
        SetNativeMemberPresentation(false);
        SetMemberViewWarning(null);
        TraceNativeRuntimeState();
        return true;
    }

    private NativeFenceLayoutState CreateNativeFenceLayoutState(
        NativeDesktopFenceLayoutResult layout,
        NativeDesktopSnapshot snapshot,
        DesktopLayout desktopLayout,
        IReadOnlyList<FenceConfig>? fenceConfigs = null)
    {
        var generation = Interlocked.Increment(ref _nativeFenceLayoutGeneration);
        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        var header = (int)Math.Round(36 * scale);
        var fences = new List<NativeFenceContentBounds>();
        var members = new List<NativeFenceMemberPlacement>();
        var effectiveFences = fenceConfigs ?? _config.Fences;
        var memberIdentities = effectiveFences
            .SelectMany(fence => fence.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .Where(identity => identity.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var fence in effectiveFences)
        {
            var canvasBounds = MonitorLayoutService.ToCanvasBounds(fence, desktopLayout);
            var topLeft = DesktopCoordinateMapper.CanvasToScreenPixels(canvasBounds.X, canvasBounds.Y, desktopLayout);
            var left = (int)Math.Round(topLeft.X);
            var top = (int)Math.Round(topLeft.Y) + header;
            var right = left + (int)Math.Round(canvasBounds.Width * scale);
            var bottom = (int)Math.Round(topLeft.Y + canvasBounds.Height * scale);
            fences.Add(new NativeFenceContentBounds(fence.Id, left, top, right, bottom));

            foreach (var item in FenceMemberLayoutEngine.OrderItems(fence))
            {
                var identity = NativeDesktopFenceLayoutService.ResolveIdentity(item);
                if (identity.Length == 0 || !layout.Positions.TryGetValue(identity, out var position)) continue;
                var slotLeft = snapshot.ViewOriginScreen.X + position.X;
                var slotTop = snapshot.ViewOriginScreen.Y + position.Y;
                members.Add(new NativeFenceMemberPlacement(
                    identity,
                    fence.Id,
                    item.ManualOrder,
                    position.X,
                    position.Y,
                    slotLeft,
                    slotTop,
                    slotLeft + Math.Max(48, snapshot.Spacing.X),
                    slotTop + Math.Max(48, snapshot.Spacing.Y)));
            }
        }

        var looseItems = snapshot.Items
            .Select(item => new
            {
                Item = item,
                Identity = NativeDesktopIdentity.Normalize(item.ShellIdentity)
            })
            .Where(item => item.Identity.Length > 0 && !memberIdentities.Contains(item.Identity))
            .Select(item =>
            {
                var position = layout.EffectiveLoosePositions.TryGetValue(item.Identity, out var desired)
                    ? desired
                    : item.Item.Position;
                return new NativeDesktopLoosePlacement(item.Item.ShellIdentity, position.X, position.Y);
            })
            .ToList();

        return new NativeFenceLayoutState(generation, fences, members, looseItems);
    }

    private void SetNativeMemberPresentation(bool enabled)
    {
        _useNativeFenceMembers = enabled;
        if (DataContext is MainViewModel viewModel)
        {
            foreach (var fence in viewModel.Fences) fence.UseNativeMembers = enabled;
        }

        if (!enabled)
        {
            _nativeMemberPlacements = [];
            ClearNativeMemberHoles();
        }
    }

    private void UpdateNativeMemberHoles(NativeFenceLayoutState state, DesktopLayout desktopLayout)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var scale = Math.Max(0.01, desktopLayout.RootDpiScale);
        foreach (var fence in viewModel.Fences)
        {
            fence.NativeMemberHoles = state.Members
                .Where(member => string.Equals(member.FenceId, fence.Id, StringComparison.OrdinalIgnoreCase))
                .Select(member =>
                {
                    var canvas = DesktopCoordinateMapper.ScreenPixelsToCanvas(
                        member.SlotLeft,
                        member.SlotTop,
                        desktopLayout);
                    return new FenceBounds(
                        canvas.X - fence.CanvasX,
                        canvas.Y - fence.CanvasY - 36,
                        (member.SlotRight - member.SlotLeft) / scale,
                        (member.SlotBottom - member.SlotTop) / scale);
                })
                .ToList();
        }
    }

    private void ClearNativeMemberHoles()
    {
        if (DataContext is MainViewModel viewModel)
        {
            foreach (var fence in viewModel.Fences)
            {
                fence.NativeMemberHoles = [];
            }
        }
    }

    private void SetMemberViewWarning(string? warning)
    {
        if (DataContext is MainViewModel viewModel)
        {
            foreach (var fence in viewModel.Fences)
            {
                fence.MemberViewWarning = warning;
            }
        }
    }

    private bool IsNativeMemberSlotPoint(int screenX, int screenY) =>
        _useNativeFenceMembers && NativeFenceInputRouting.IsMemberSlotPoint(
            _nativeMemberPlacements,
            screenX,
            screenY);

    private bool HaveNativeDesktopPositionsChanged(NativeDesktopSnapshot snapshot)
    {
        if (_lastNativeDesktopPositions.Count == 0)
        {
            return false;
        }

        var current = snapshot.Items.ToDictionary(
            item => NativeDesktopIdentity.Normalize(item.ShellIdentity),
            item => item.Position,
            StringComparer.OrdinalIgnoreCase);
        return current.Count != _lastNativeDesktopPositions.Count ||
            current.Any(pair =>
                !_lastNativeDesktopPositions.TryGetValue(pair.Key, out var previous) ||
                previous != pair.Value);
    }

    private void RememberNativeDesktopPositions(
        NativeDesktopSnapshot snapshot,
        IReadOnlyDictionary<string, NativeDesktopPoint> appliedPositions)
    {
        var remembered = snapshot.Items.ToDictionary(
            item => NativeDesktopIdentity.Normalize(item.ShellIdentity),
            item => item.Position,
            StringComparer.OrdinalIgnoreCase);
        foreach (var pair in appliedPositions)
        {
            remembered[NativeDesktopIdentity.Normalize(pair.Key)] = pair.Value;
        }

        _lastNativeDesktopPositions = remembered;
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

        var result = DesktopItemRenameService.TryRename(item.Path, dialog.ItemName);
        if (!result.Succeeded)
        {
            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                ShowPrimaryMessageBox(result.ErrorMessage, "重命名", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            return;
        }

        item.Path = result.NewPath;
        item.ShellIdentity = result.NewPath;
        item.DisplayName = result.DisplayName;
        _shellProxyMemberViewApplied = false;
        RequestSave();
        ScheduleDesktopSync(result.NewPath);
    }

    public void ShowFastItemMenu(FenceItemConfig item, System.Windows.Point screenPoint)
    {
        CloseFenceMenu("fast item menu opened");
        CloseDesktopMenu("fast item menu opened");
        CloseCoverMenu("fast item menu opened");
        CloseFastItemMenu();

        var menu = new ContextMenu();
        var labels = ShellFallbackMenuLabels.Create();
        menu.Items.Add(CreateMenuItem(labels[0], () => _launcher.Open(GetShellTarget(item))));
        menu.Items.Add(CreateMenuItem(labels[1], () => RenameItem(item)));
        menu.Items.Add(CreateMenuItem(labels[2], () => OpenContainingFolder(item.Path)));
        menu.Items.Add(CreateMenuItem(labels[3], () => OpenProperties(item.Path)));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("更多选项", () => ShowNativeItemMenu(item, screenPoint)));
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
                    if (request.StillMatchesItem())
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

    private static ItemImageLoadRequest CreateImageRequest(FenceItemConfig item, string? viewMode)
    {
        var shellTarget = string.IsNullOrWhiteSpace(item.ShellIdentity) ? item.Path : item.ShellIdentity;
        return new ItemImageLoadRequest(item, shellTarget, item.CoverImagePath, viewMode);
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

    public void ShowNativeItemMenu(FenceItemConfig item, System.Windows.Point screenPoint)
    {
        var shellTarget = GetShellTarget(item);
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
        var showFallbackMenu = false;

        try
        {
            owner.Show();
            owner.Activate();
            if (_shellContextMenu.TryShow(shellTarget, owner, screenPoint, out var action))
            {
                if (action == ShellContextMenuAction.Rename)
                {
                    RenameItem(item);
                }
            }
            else
            {
                showFallbackMenu = true;
            }
        }
        finally
        {
            owner.Close();
            ScheduleDesktopSync(shellTarget);
            ScheduleDesktopLayerZOrderRestore();
        }

        if (showFallbackMenu)
        {
            ShowFastItemMenu(item, screenPoint);
        }
    }

    private static MenuItem CreateMenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private static string GetShellTarget(FenceItemConfig item) =>
        string.IsNullOrWhiteSpace(item.ShellIdentity) ? item.Path : item.ShellIdentity;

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

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);
}
