using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DesktopBeautifier.App;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Views;

public partial class FenceControl : System.Windows.Controls.UserControl
{
    private readonly FileLauncher _launcher = new();
    private readonly ShellContextMenuService _shellContextMenu = new();
    private System.Windows.Point _itemDragStart;
    private FenceItemConfig? _dragItem;
    private bool _suppressNextClick;

    public FenceControl()
    {
        InitializeComponent();
    }

    private void OnTitleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not FenceViewModel fence || Window.GetWindow(this) is not MainWindow window)
        {
            return;
        }

        var start = e.GetPosition(window);
        var originalX = fence.X;
        var originalY = fence.Y;
        CaptureMouse();

        System.Windows.Input.MouseEventHandler? move = null;
        MouseButtonEventHandler? up = null;

        move = (_, args) =>
        {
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

    private void OnDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (DataContext is not FenceViewModel fence)
        {
            return;
        }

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
            Window.GetWindow(this) is not { } owner)
        {
            return;
        }

        e.Handled = true;
        SelectItem(item);

        var screenPoint = PointToScreen(e.GetPosition(this));
        if (_shellContextMenu.TryShow(item.Path, owner, screenPoint))
        {
            (owner as MainWindow)?.ScheduleDesktopSync(item.Path);
        }
        else
        {
            ShowFallbackItemMenu(item.Path);
        }
    }

    private void OnFenceDragOver(object sender, System.Windows.DragEventArgs e)
    {
        ApplyDragEffects(e);
    }

    private void OnItemDragOver(object sender, System.Windows.DragEventArgs e)
    {
        ApplyDragEffects(e);
    }

    private static void ApplyDragEffects(System.Windows.DragEventArgs e)
    {
        if (FenceDragData.HasInternalDragData(e.Data) ||
            e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = FenceDragData.HasInternalDragData(e.Data)
                ? System.Windows.DragDropEffects.Move
                : System.Windows.DragDropEffects.Copy;
            e.Handled = true;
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
        if (DataContext is FenceViewModel fence)
        {
            var window = Window.GetWindow(this) as MainWindow;
            if (window is not null)
            {
                window.SetFenceBounds(
                    fence,
                    fence.X,
                    fence.Y,
                    fence.Width + e.HorizontalChange,
                    fence.Height + e.VerticalChange);
                window.RequestSave();
            }
        }
    }

    private void OnFenceContextMenuOpened(object sender, RoutedEventArgs e)
    {
        if (DataContext is not FenceViewModel fence)
        {
            return;
        }

        SmallIconMenuItem.IsChecked = fence.IconSize == "small";
        MediumIconMenuItem.IsChecked = fence.IconSize == "medium";
        LargeIconMenuItem.IsChecked = fence.IconSize == "large";
        ShowLabelsMenuItem.IsChecked = fence.ShowLabels;
        ManualSortMenuItem.IsChecked = fence.SortMode == "manual";
        NameSortMenuItem.IsChecked = fence.SortMode == "name";
        TypeSortMenuItem.IsChecked = fence.SortMode == "type";
        ModifiedTimeSortMenuItem.IsChecked = fence.SortMode == "modifiedTime";
    }

    private void OnRenameFenceClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not FenceViewModel fence || Window.GetWindow(this) is not MainWindow window)
        {
            return;
        }

        var dialog = new RenameFenceWindow(fence.Title)
        {
            Owner = window
        };

        if (dialog.ShowDialog() == true)
        {
            fence.Rename(dialog.FenceTitle);
            window.RequestSave();
        }
    }

    private void OnIconSizeClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is FenceViewModel fence && sender is MenuItem { Tag: string size })
        {
            fence.SetIconSize(size);
            (Window.GetWindow(this) as MainWindow)?.RequestSave();
        }
    }

    private void OnShowLabelsClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is FenceViewModel fence)
        {
            fence.ToggleShowLabels();
            (Window.GetWindow(this) as MainWindow)?.RequestSave();
        }
    }

    private void OnSortModeClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is FenceViewModel fence && sender is MenuItem { Tag: string mode })
        {
            fence.SetSortMode(mode);
            (Window.GetWindow(this) as MainWindow)?.RequestSave();
        }
    }

    private void OnNewFenceClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow { DataContext: MainViewModel mainViewModel } window)
        {
            mainViewModel.AddFence();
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

        var result = System.Windows.MessageBox.Show(
            window,
            "只会移除这个分区，不会删除里面的桌面图标或文件。确定删除吗？",
            "删除分区",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        mainViewModel.RemoveFence(fence);
        window.RequestSave();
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
}
