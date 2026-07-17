using System.Diagnostics;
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

    public FenceControl()
    {
        InitializeComponent();
        AddHandler(
            PreviewMouseRightButtonUpEvent,
            new MouseButtonEventHandler(OnFenceMouseRightButtonUp),
            handledEventsToo: true);
    }

    private void OnTitleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not FenceViewModel fence || Window.GetWindow(this) is not MainWindow window)
        {
            return;
        }

        if (!window.CanManipulateFence(fence))
        {
            e.Handled = true;
            return;
        }

        var start = e.GetPosition(window);
        var originalX = fence.CanvasX;
        var originalY = fence.CanvasY;
        if (!window.BeginFenceLayoutInteraction())
        {
            e.Handled = true;
            return;
        }

        var session = new FenceDragSession(
            new FenceBounds(originalX, originalY, fence.Width, fence.Height),
            FenceSnapMode.Move,
            start.X,
            start.Y);
        if (!CaptureMouse())
        {
            window.EndFenceLayoutInteraction();
            return;
        }

        System.Windows.Input.MouseEventHandler? move = null;
        MouseButtonEventHandler? up = null;
        System.Windows.Input.MouseEventHandler? lostCapture = null;
        System.Windows.Input.KeyEventHandler? keyDown = null;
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
            window.PreviewKeyDown -= keyDown;
            CompositionTarget.Rendering -= rendering;
            try
            {
                if (commit)
                {
                    window.CommitFenceBounds(fence, session.Commit(), FenceSnapMode.Move, session.SnapState);
                }
                else
                {
                    window.CancelFenceBounds(fence, session.Cancel());
                }
            }
            finally
            {
                window.EndFenceLayoutInteraction();
            }

            fence.VisualState.IsSnapHighlighted = false;
            window.ClearSnapGuides();
        }

        move = (_, args) =>
        {
            var current = args.GetPosition(window);
            session.UpdateFromPointer(current.X, current.Y);
        };

        up = (_, _) =>
        {
            Finish(commit: true);
            ReleaseMouseCapture();
        };

        lostCapture = (_, _) => Finish(commit: true);
        keyDown = (_, args) =>
        {
            if (args.Key != Key.Escape)
            {
                return;
            }

            Finish(commit: false);
            ReleaseMouseCapture();
            args.Handled = true;
        };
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
        window.PreviewKeyDown += keyDown;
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
                (Window.GetWindow(this) as MainWindow)?.NotifyFenceMembershipChanged();
            }

            e.Effects = System.Windows.DragDropEffects.Move;
            e.Handled = true;
            return;
        }

        if (TryGetDraggedFenceItem(e, out sourceFenceId, out sourceItemId) &&
            Window.GetWindow(this) is MainWindow owner &&
            owner.TransferFenceMember(sourceFenceId, sourceItemId, fence.Id))
        {
            fence.VisualState.Clear();
            e.Effects = System.Windows.DragDropEffects.Move;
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
            fence.AddItem(path);
            RemoveVirtualDesktopItemIfNeeded(path);
        }

        var isMoveDrag = isInternalDrag;
        MoveFromSourceFenceIfNeeded(e, fence);
        (Window.GetWindow(this) as MainWindow)?.NotifyFenceMembershipChanged();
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
            _launcher.Open(string.IsNullOrWhiteSpace(item.ShellIdentity) ? item.Path : item.ShellIdentity);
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
        var session = new FenceMemberDragSession(fence.Id, _dragItem.Id);
        System.Windows.QueryContinueDragEventHandler? queryContinueDrag = null;
        var dragElement = dragSource as UIElement;
        if (dragElement is not null)
        {
            queryContinueDrag = (_, args) =>
            {
                if (args.EscapePressed)
                {
                    session.Cancel();
                }
            };
            dragElement.AddHandler(System.Windows.DragDrop.QueryContinueDragEvent, queryContinueDrag);
        }
        window?.SetDesktopDragSurfaceActive(true);
        try
        {
            var effect = System.Windows.DragDrop.DoDragDrop(
                dragSource,
                FenceDragData.CreateFenceItemData(_dragItem, fence.Id),
                System.Windows.DragDropEffects.Move);
            window?.CompleteFenceMemberDrag(session, effect);
        }
        finally
        {
            if (queryContinueDrag is not null && dragElement is not null)
            {
                dragElement.RemoveHandler(System.Windows.DragDrop.QueryContinueDragEvent, queryContinueDrag);
            }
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
        owner.ShowNativeItemMenu(item, screenPoint);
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
                (Window.GetWindow(this) as MainWindow)?.NotifyFenceMembershipChanged();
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

        if (!window.CanManipulateFence(fence))
        {
            return;
        }

        if (!window.BeginFenceLayoutInteraction())
        {
            return;
        }

        _resizeFence = fence;
        _resizeWindow = window;
        var pointer = Mouse.GetPosition(window);
        _resizeSession = new FenceDragSession(
            new FenceBounds(fence.CanvasX, fence.CanvasY, fence.Width, fence.Height),
            FenceSnapMode.Resize,
            pointer.X,
            pointer.Y);
        CompositionTarget.Rendering += OnResizeRendering;
    }

    private void OnResizeDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_resizeSession is { } session)
        {
            IInputElement pointerTarget = _resizeWindow is null ? this : _resizeWindow;
            var pointer = Mouse.GetPosition(pointerTarget);
            session.UpdateFromPointer(pointer.X, pointer.Y);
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
            try
            {
                if (e.Canceled)
                {
                    window.CancelFenceBounds(fence, session.Cancel());
                }
                else
                {
                    window.CommitFenceBounds(fence, session.Commit(), FenceSnapMode.Resize, session.SnapState);
                }
            }
            finally
            {
                window.EndFenceLayoutInteraction();
                fence.VisualState.IsSnapHighlighted = false;
                window.ClearSnapGuides();
            }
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

        window.RemoveFence(fence);
    }

    private void MoveFromSourceFenceIfNeeded(System.Windows.DragEventArgs e, FenceViewModel targetFence)
    {
        if (!TryGetDraggedFenceItem(e, out var sourceFenceId, out var sourceItemId) ||
            sourceFenceId == targetFence.Id ||
            Window.GetWindow(this) is not MainWindow { DataContext: MainViewModel mainViewModel })
        {
            return;
        }

        mainViewModel.RemoveItem(sourceFenceId, sourceItemId);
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
