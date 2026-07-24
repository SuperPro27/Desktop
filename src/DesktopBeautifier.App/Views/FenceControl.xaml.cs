using System.Diagnostics;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DesktopBeautifier.App;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Views;

public partial class FenceControl : System.Windows.Controls.UserControl
{
    private readonly FileLauncher _launcher = new();
    private System.Windows.Point _itemDragStart;
    private FenceItemConfig? _dragItem;
    private bool _suppressNextClick;
    private FenceDragSession? _resizeSession;
    private FenceViewModel? _resizeFence;
    private MainWindow? _resizeWindow;
    private System.Windows.Point _resizePointerStart;
    private FenceViewModel? _observedFence;
    private bool _scrollBarEvaluationPending;

    public FenceControl()
    {
        InitializeComponent();
        Loaded += OnFenceControlLoaded;
        Unloaded += OnFenceControlUnloaded;
        DataContextChanged += OnFenceControlDataContextChanged;
        AddHandler(
            PreviewMouseRightButtonUpEvent,
            new MouseButtonEventHandler(OnFenceMouseRightButtonUp),
            handledEventsToo: true);
    }

    private void OnFenceControlLoaded(object sender, RoutedEventArgs e)
    {
        ObserveFence(DataContext as FenceViewModel);
        ScheduleScrollBarEvaluation();
    }

    private void OnFenceControlUnloaded(object sender, RoutedEventArgs e)
    {
        ObserveFence(null);
    }

    private void OnFenceControlDataContextChanged(
        object sender,
        DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded)
        {
            ObserveFence(e.NewValue as FenceViewModel);
        }
    }

    private void ObserveFence(FenceViewModel? fence)
    {
        if (ReferenceEquals(_observedFence, fence))
        {
            return;
        }

        if (_observedFence is not null)
        {
            _observedFence.PropertyChanged -= OnObservedFencePropertyChanged;
            _observedFence.Items.CollectionChanged -= OnObservedFenceItemsChanged;
        }

        _observedFence = fence;
        if (_observedFence is not null)
        {
            _observedFence.PropertyChanged += OnObservedFencePropertyChanged;
            _observedFence.Items.CollectionChanged += OnObservedFenceItemsChanged;
        }

        ScheduleScrollBarEvaluation();
    }

    private void OnObservedFenceItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ScheduleScrollBarEvaluation();
    }

    private void OnObservedFencePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FenceViewModel.Width) or
            nameof(FenceViewModel.Height) or
            nameof(FenceViewModel.ItemWidth) or
            nameof(FenceViewModel.ItemMinHeight) or
            nameof(FenceViewModel.IconPixels) or
            nameof(FenceViewModel.ShowLabels) or
            nameof(FenceViewModel.ViewMode) or
            nameof(FenceViewModel.Collapsed))
        {
            ScheduleScrollBarEvaluation();
        }
    }

    private void OnContentScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ScheduleScrollBarEvaluation();
    }

    private void ScheduleScrollBarEvaluation()
    {
        if (!IsLoaded ||
            _scrollBarEvaluationPending)
        {
            return;
        }

        _scrollBarEvaluationPending = true;
        Dispatcher.BeginInvoke(() =>
        {
            _scrollBarEvaluationPending = false;
            if (!IsLoaded)
            {
                return;
            }

            var fence = DataContext as FenceViewModel;
            var padding = ContentScrollViewer.Padding;
            var showScrollBar = fence is not null &&
                !fence.Collapsed &&
                FenceScrollBarPolicy.ShouldShowVerticalScrollBar(
                    fence.Items.Count,
                    ContentScrollViewer.ActualWidth - padding.Left - padding.Right,
                    ContentScrollViewer.ActualHeight - padding.Top - padding.Bottom,
                    fence.ItemWidth,
                    fence.ItemMinHeight,
                    fence.IconPixels,
                    fence.ShowLabels,
                    fence.ViewMode);
            ContentScrollViewer.VerticalScrollBarVisibility = showScrollBar
                ? ScrollBarVisibility.Visible
                : ScrollBarVisibility.Hidden;
            if (!showScrollBar)
            {
                ContentScrollViewer.ScrollToTop();
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnTitleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not FenceViewModel fence || Window.GetWindow(this) is not MainWindow window)
        {
            return;
        }

        var start = e.GetPosition(window);
        var originalX = fence.CanvasX;
        var originalY = fence.CanvasY;
        var session = new FenceDragSession(
            new FenceBounds(originalX, originalY, fence.Width, fence.Height),
            FenceSnapMode.Move);
        CaptureMouse();

        System.Windows.Input.MouseEventHandler? move = null;
        MouseButtonEventHandler? up = null;
        System.Windows.Input.MouseEventHandler? lostCapture = null;
        EventHandler? rendering = null;
        var finished = false;

        void Finish(bool commit)
        {
            if (finished)
            {
                return;
            }

            finished = true;
            MouseMove -= move;
            MouseLeftButtonUp -= up;
            LostMouseCapture -= lostCapture;
            CompositionTarget.Rendering -= rendering;
            if (commit)
            {
                window.CommitFenceBounds(fence, session.Commit(), FenceSnapMode.Move, session.SnapState);
            }
            else
            {
                window.PreviewFenceBounds(fence, session.Cancel(), FenceSnapMode.Move);
            }

            fence.VisualState.IsSnapHighlighted = false;
            window.ClearSnapGuides();
        }

        move = (_, args) =>
        {
            var current = args.GetPosition(window);
            session.Update(new FenceBounds(
                originalX + current.X - start.X,
                originalY + current.Y - start.Y,
                fence.Width,
                fence.Height));
        };

        up = (_, _) =>
        {
            Finish(commit: true);
            ReleaseMouseCapture();
        };

        lostCapture = (_, _) => Finish(commit: true);
        rendering = (_, args) =>
        {
            if (args is RenderingEventArgs frame && session.TryTakeFrame(frame.RenderingTime, out var bounds))
            {
                window.PreviewFenceBounds(fence, bounds, FenceSnapMode.Move, session.SnapState);
            }
        };

        MouseMove += move;
        MouseLeftButtonUp += up;
        LostMouseCapture += lostCapture;
        CompositionTarget.Rendering += rendering;
        e.Handled = true;
    }

    private void OnToggleCollapsed(object sender, RoutedEventArgs e)
    {
        if (DataContext is FenceViewModel fence)
        {
            fence.ToggleCollapsed();
            (Window.GetWindow(this) as MainWindow)?.RequestSave();
        }
    }

    private void OnFenceMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        var isFenceItemSource = FindAncestor<FenceItemConfig>(e.OriginalSource as DependencyObject) is not null;
        FenceMenuTrace.Write($"FenceControl right-click received itemSource={isFenceItemSource} handled={e.Handled}");
        if (!FenceMenuInteractionPolicy.ShouldOpenFenceMenuForRightClick(isFenceItemSource))
        {
            return;
        }

        if (DataContext is not FenceViewModel fence ||
            Window.GetWindow(this) is not MainWindow window)
        {
            FenceMenuTrace.Write("FenceControl right-click ignored missing fence or window");
            return;
        }

        window.ShowFenceMenu(fence, e.GetPosition(window));
        e.Handled = true;
    }

    private void OnFenceMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (DataContext is FenceViewModel fence &&
            Window.GetWindow(this) is MainWindow window)
        {
            window.SetKeyboardTargetFence(fence);
        }
    }

    private void OnFenceMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (DataContext is FenceViewModel fence &&
            Window.GetWindow(this) is MainWindow window)
        {
            window.ClearKeyboardTargetFence(fence);
        }
    }

    private void OnFenceContentMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (Window.GetWindow(this) is not MainWindow window)
        {
            return;
        }

        var source = e.OriginalSource as DependencyObject;
        var isFenceItemSource = FindAncestor<FenceItemConfig>(source) is not null;
        var isScrollBarSource =
            FindAncestor<System.Windows.Controls.Primitives.ScrollBar>(source) is not null ||
            FindAncestor<Thumb>(source) is not null;
        window.ClearSelectionFromFenceMouseDown(
            isFenceItemSource,
            isFenceContentBlank: !isFenceItemSource && !isScrollBarSource);
    }

    private void OnDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (DataContext is not FenceViewModel fence)
        {
            return;
        }

        fence.VisualState.Clear();
        if (TryGetDraggedFenceItem(e, out var sourceFenceId, out var sourceItemId) &&
            sourceFenceId == fence.Id)
        {
            if (fence.MoveItemBefore(sourceItemId, null))
            {
                (Window.GetWindow(this) as MainWindow)?.RequestSave();
            }

            e.Effects = System.Windows.DragDropEffects.Move;
            e.Handled = true;
            return;
        }

        var window = Window.GetWindow(this) as MainWindow;
        if (TryGetDraggedVirtualDesktopItem(e, out var desktopItemId))
        {
            var moved = window?.MoveDesktopItemToFence(fence, desktopItemId) == true;
            e.Effects = moved
                ? System.Windows.DragDropEffects.Move
                : System.Windows.DragDropEffects.None;
            e.Handled = true;
            return;
        }

        if (TryGetDraggedFenceItem(e, out sourceFenceId, out sourceItemId))
        {
            var moved = window?.MoveFenceItemToFence(sourceFenceId, sourceItemId, fence) == true;
            e.Effects = moved
                ? System.Windows.DragDropEffects.Move
                : System.Windows.DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var isInternalDrag = FenceDragData.TryGetInternalPath(e.Data, out var internalPath);
        var paths = e.Data.GetData(System.Windows.DataFormats.FileDrop) as string[] ??
            (isInternalDrag ? [internalPath] : null);
        if (paths is null)
        {
            return;
        }

        foreach (var path in paths)
        {
            var item = fence.AddItem(path);
            window?.RefreshFenceItemImage(fence, item);
            RemoveVirtualDesktopItemIfNeeded(path);
        }

        var isMoveDrag = isInternalDrag;
        window?.RequestSave();
        e.Effects = isMoveDrag ? System.Windows.DragDropEffects.Move : System.Windows.DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnItemMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var isCoverButtonSource =
            FindAncestor<System.Windows.Controls.Button>(e.OriginalSource as DependencyObject) is System.Windows.Controls.Button { Name: "CoverButton" };
        if (FenceItemCoverInteraction.ShouldLetCoverButtonHandlePreviewMouseDown(isCoverButtonSource))
        {
            return;
        }

        if ((sender as FrameworkElement)?.DataContext is not FenceItemConfig item)
        {
            return;
        }

        if (DesktopMouseInteraction.ShouldOpenFromMouseDown(e.ClickCount))
        {
            _suppressNextClick = true;
            _dragItem = null;
            _launcher.Open(item.ShellIdentity, new System.Windows.Interop.WindowInteropHelper(Window.GetWindow(this)).Handle);
            e.Handled = true;
            return;
        }

        _itemDragStart = e.GetPosition(this);
        _dragItem = item;
        _suppressNextClick = false;
        SelectItem(item);
    }

    private void OnCoverButtonClick(object sender, RoutedEventArgs e)
    {
        if (TryShowCoverMenu(sender))
        {
            e.Handled = true;
        }
    }

    private void OnCoverButtonPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (TryShowCoverMenu(sender))
        {
            e.Handled = true;
        }
    }

    private bool TryShowCoverMenu(object sender)
    {
        if (sender is not FrameworkElement { Tag: FenceItemConfig item } button ||
            DataContext is not FenceViewModel fence ||
            Window.GetWindow(this) is not MainWindow window)
        {
            return false;
        }

        window.ShowCoverMenu(fence, item, button.PointToScreen(new System.Windows.Point(0, button.ActualHeight)));
        return true;
    }

    private void OnItemMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed ||
            _dragItem is null ||
            DataContext is not FenceViewModel fence ||
            sender is not DependencyObject dragSource)
        {
            return;
        }

        var current = e.GetPosition(this);
        if (Math.Abs(current.X - _itemDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _itemDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _suppressNextClick = true;
        var window = Window.GetWindow(this) as MainWindow;
        window?.SetDesktopDragSurfaceActive(true);
        try
        {
            System.Windows.DragDrop.DoDragDrop(
                dragSource,
                FenceDragData.CreateFenceItemData(_dragItem, fence.Id),
                System.Windows.DragDropEffects.Move);
        }
        finally
        {
            window?.SetDesktopDragSurfaceActive(false);
            _dragItem = null;
        }
    }

    private void OnItemMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_suppressNextClick)
        {
            _suppressNextClick = false;
            return;
        }

        _dragItem = null;
    }

    private void OnItemMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FenceItemConfig item ||
            Window.GetWindow(this) is not MainWindow owner)
        {
            return;
        }

        e.Handled = true;
        SelectItem(item);

        var screenPoint = PointToScreen(e.GetPosition(this));
        owner.ShowFastItemMenu(item, screenPoint);
    }

    private void OnFenceDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (DataContext is FenceViewModel fence)
        {
            ApplyDragEffects(e, fence, insertionBeforeItemId: null);
        }
    }

    private void OnItemDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (DataContext is not FenceViewModel fence ||
            (sender as FrameworkElement)?.DataContext is not FenceItemConfig targetItem)
        {
            return;
        }

        var insertionBeforeItemId =
            TryGetDraggedFenceItem(e, out var sourceFenceId, out _) &&
            sourceFenceId == fence.Id &&
            fence.SortMode == "manual"
                ? targetItem.Id
                : null;
        ApplyDragEffects(e, fence, insertionBeforeItemId);
    }

    private static void ApplyDragEffects(
        System.Windows.DragEventArgs e,
        FenceViewModel fence,
        string? insertionBeforeItemId)
    {
        if (FenceDragData.HasInternalDragData(e.Data) ||
            e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = FenceDragData.HasInternalDragData(e.Data)
                ? System.Windows.DragDropEffects.Move
                : System.Windows.DragDropEffects.Copy;
            fence.VisualState.IsDropTargetHighlighted = true;
            fence.VisualState.InsertionBeforeItemId = insertionBeforeItemId;
            e.Handled = true;
        }
    }

    private void OnFenceDragLeave(object sender, System.Windows.DragEventArgs e)
    {
        if (DataContext is FenceViewModel fence)
        {
            fence.VisualState.Clear();
        }
    }

    private void OnItemDragLeave(object sender, System.Windows.DragEventArgs e)
    {
        if (DataContext is FenceViewModel fence)
        {
            fence.VisualState.InsertionBeforeItemId = null;
        }
    }

    private void OnItemDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (DataContext is not FenceViewModel fence ||
            (sender as FrameworkElement)?.DataContext is not FenceItemConfig targetItem)
        {
            return;
        }

        if (TryGetDraggedFenceItem(e, out var sourceFenceId, out var sourceItemId) &&
            sourceFenceId == fence.Id)
        {
            fence.VisualState.Clear();
            if (fence.MoveItemBefore(sourceItemId, targetItem.Id))
            {
                (Window.GetWindow(this) as MainWindow)?.RequestSave();
            }

            e.Effects = System.Windows.DragDropEffects.Move;
            e.Handled = true;
            return;
        }

        OnDrop(sender, e);
    }

    private void OnResizeDragStarted(object sender, DragStartedEventArgs e)
    {
        if (DataContext is not FenceViewModel fence || Window.GetWindow(this) is not MainWindow window)
        {
            return;
        }

        _resizeFence = fence;
        _resizeWindow = window;
        _resizeSession = new FenceDragSession(
            new FenceBounds(fence.CanvasX, fence.CanvasY, fence.Width, fence.Height),
            FenceSnapMode.Resize);
        _resizePointerStart = Mouse.GetPosition(window);
        CompositionTarget.Rendering += OnResizeRendering;
    }

    private void OnResizeDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_resizeSession is { } session && _resizeWindow is { } window)
        {
            var current = Mouse.GetPosition(window);
            session.UpdateResizeFromPointer(
                _resizePointerStart.X,
                _resizePointerStart.Y,
                current.X,
                current.Y);
        }
    }

    private void OnResizeRendering(object? sender, EventArgs e)
    {
        if (e is RenderingEventArgs frame &&
            _resizeSession is { } session &&
            _resizeFence is { } fence &&
            _resizeWindow is { } window &&
            session.TryTakeFrame(frame.RenderingTime, out var bounds))
        {
            window.PreviewFenceBounds(fence, bounds, FenceSnapMode.Resize, session.SnapState);
        }
    }

    private void OnResizeDragCompleted(object sender, DragCompletedEventArgs e)
    {
        CompositionTarget.Rendering -= OnResizeRendering;
        if (_resizeSession is { } session &&
            _resizeFence is { } fence &&
            _resizeWindow is { } window)
        {
            window.CommitFenceBounds(fence, session.Commit(), FenceSnapMode.Resize, session.SnapState);
            fence.VisualState.IsSnapHighlighted = false;
            window.ClearSnapGuides();
        }

        _resizeSession = null;
        _resizeFence = null;
        _resizeWindow = null;
    }

    private void OnDeleteFenceClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not FenceViewModel fence ||
            Window.GetWindow(this) is not MainWindow { DataContext: MainViewModel mainViewModel } window)
        {
            return;
        }

        var confirmation = FenceChromeButtonLabels.CreateDeleteFenceConfirmation();
        var result = window.ShowPrimaryMessageBox(
            confirmation.Message,
            confirmation.Title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        mainViewModel.RemoveFence(fence);
        window.RequestSave();
    }

    private void RemoveVirtualDesktopItemIfNeeded(string path)
    {
        if (Window.GetWindow(this) is MainWindow { DataContext: MainViewModel mainViewModel })
        {
            mainViewModel.RemoveDesktopItemByPath(path);
        }
    }

    private void SelectItem(FenceItemConfig item)
    {
        if (Window.GetWindow(this) is MainWindow { DataContext: MainViewModel mainViewModel })
        {
            mainViewModel.SelectItem(item);
        }
    }

    private static bool TryGetDraggedFenceItem(System.Windows.DragEventArgs e, out string sourceFenceId, out string sourceItemId)
    {
        sourceFenceId = e.Data.GetData(FenceDragData.SourceFenceIdFormat) as string ?? string.Empty;
        sourceItemId = e.Data.GetData(FenceDragData.SourceItemIdFormat) as string ?? string.Empty;
        return sourceFenceId.Length > 0 && sourceItemId.Length > 0;
    }

    private static bool TryGetDraggedVirtualDesktopItem(
        System.Windows.DragEventArgs e,
        out string itemId)
    {
        itemId = e.Data.GetData(FenceDragData.VirtualDesktopItemIdFormat) as string ?? string.Empty;
        return itemId.Length > 0;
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

        if (source is FrameworkContentElement { Parent: DependencyObject contentParent })
        {
            return contentParent;
        }

        return VisualTreeHelper.GetParent(source);
    }
}
