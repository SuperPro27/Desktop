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
            fence.X = originalX + current.X - start.X;
            fence.Y = originalY + current.Y - start.Y;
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

        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is not string[] paths)
        {
            return;
        }

        foreach (var path in paths)
        {
            fence.AddItem(path);
        }

        (Window.GetWindow(this) as MainWindow)?.RequestSave();
    }

    private void OnItemMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FenceItemConfig item)
        {
            _launcher.Open(item.Path);
        }
    }

    private void OnResizeDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (DataContext is FenceViewModel fence)
        {
            fence.Width += e.HorizontalChange;
            fence.Height += e.VerticalChange;
            (Window.GetWindow(this) as MainWindow)?.RequestSave();
        }
    }
}
