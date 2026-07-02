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
    private System.DateTime _lastResizeTrigger = System.DateTime.MinValue;

    public FenceControl()
    {
        InitializeComponent();
        AddHandler(
            MouseRightButtonDownEvent,
            new MouseButtonEventHandler(OnFenceMouseRightButtonDown),
            handledEventsToo: true);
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
        CaptureMouse();

        System.Windows.Input.MouseEventHandler? move = null;
        MouseButtonEventHandler? up = null;
        System.DateTime lastTrigger = System.DateTime.MinValue;
        move = (_, args) =>
        {
            var now = System.DateTime.UtcNow;
            if ((now - lastTrigger).TotalMilliseconds < 8.3)
            {
                return;
            }
            lastTrigger = now;

            var current = args.GetPosition(window);
            window.SetFenceBounds(
                fence,
                originalX + current.X - start.X,
                originalY + current.Y - start.Y,
                fence.Width,
                fence.Height);
        };

        up = (_, _) =>
        {
            MouseMove -= move;
            MouseLeftButtonUp -= up;
            ReleaseMouseCapture();
            fence.VisualState.IsSnapHighlighted = false;
            window.ClearSnapGuides();
            window.RequestSave();
        };

        MouseMove += move;
        MouseLeftButtonUp += up;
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

    private void OnFenceMouseRightButtonDown(object sender, MouseButtonEventArgs e)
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
        (Window.GetWindow(this) as MainWindow)?.RequestSave();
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
            _launcher.Open(item.Path);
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

    private void OnItemMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FenceItemConfig item ||
            Window.GetWindow(this) is not MainWindow owner)
        {
            return;
        }

        e.Handled = true;
        SelectItem(item);

        var screenPoint = PointToScreen(e.GetPosition(this));
        if (owner.TryShowNativeItemMenu(item.Path, screenPoint, out var action))
        {
            if (action == ShellContextMenuAction.Rename)
            {
                owner.RenameItem(item);
            }

            owner.ScheduleDesktopSync(item.Path);
        }
        else
        {
            ShowFallbackItemMenu(item, owner, screenPoint);
        }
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

    private void OnResizeDragDelta(object sender, DragDeltaEventArgs e)
    {
        var now = System.DateTime.UtcNow;
        if ((now - _lastResizeTrigger).TotalMilliseconds < 8.3)
        {
            return;
        }
        _lastResizeTrigger = now;

        if (DataContext is FenceViewModel fence)
        {
            var window = Window.GetWindow(this) as MainWindow;
            if (window is not null)
            {
                window.SetFenceBounds(
                    fence,
                    fence.CanvasX,
                    fence.CanvasY,
                    fence.Width + e.HorizontalChange,
                    fence.Height + e.VerticalChange,
                    FenceSnapMode.Resize);
            }
        }
    }

    private void OnResizeDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (DataContext is FenceViewModel fence)
        {
            fence.VisualState.IsSnapHighlighted = false;
        }

        if (Window.GetWindow(this) is MainWindow window)
        {
            window.ClearSnapGuides();
            window.RequestSave();
        }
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

    private void ShowFallbackItemMenu(FenceItemConfig item, MainWindow owner, System.Windows.Point screenPoint)
    {
        var menu = new ContextMenu();
        var labels = ShellFallbackMenuLabels.Create();
        menu.Items.Add(CreateMenuItem(labels[0], () => _launcher.Open(item.Path)));
        menu.Items.Add(CreateMenuItem(labels[1], () => owner.RenameItem(item)));
        menu.Items.Add(CreateMenuItem(labels[2], () => OpenContainingFolder(item.Path)));
        menu.Items.Add(CreateMenuItem(labels[3], () => OpenProperties(item.Path)));
        var position = owner.PointFromScreen(screenPoint);
        var placement = owner.ClampPopupToCurrentMonitor(position, 190, 136);
        menu.PlacementTarget = owner;
        menu.Placement = PlacementMode.RelativePoint;
        menu.HorizontalOffset = placement.X;
        menu.VerticalOffset = placement.Y;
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
