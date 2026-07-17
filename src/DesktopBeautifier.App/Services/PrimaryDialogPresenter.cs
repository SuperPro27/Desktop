using System.Windows;
using System.Windows.Threading;

namespace DesktopBeautifier.Services;

/// <summary>
/// 为桌面层应用提供统一的前台窗口展示、临时宿主与初始焦点时序。
/// </summary>
public interface IInitialDialogFocusTarget
{
    void ApplyInitialFocus(bool selectAllText);
}

public readonly record struct PrimaryDialogHostOrigin(double Left, double Top);

public sealed class PrimaryDialogPresenter
{
    private readonly Func<DesktopLayout> _layoutProvider;
    private readonly Func<PrimaryDialogHostOrigin> _hostOriginProvider;
    private readonly Action _restoreDesktopLayerZOrder;

    public PrimaryDialogPresenter(
        Func<DesktopLayout> layoutProvider,
        Func<PrimaryDialogHostOrigin> hostOriginProvider,
        Action restoreDesktopLayerZOrder)
    {
        _layoutProvider = layoutProvider;
        _hostOriginProvider = hostOriginProvider;
        _restoreDesktopLayerZOrder = restoreDesktopLayerZOrder;
    }

    public bool? ShowModal(Window dialog)
    {
        var plan = PrimaryDialogPresentationPolicy.CreateModalPlan(
            dialog is IInitialDialogFocusTarget);
        PrepareWindow(dialog, plan);
        var anchor = CreateAnchorWindow();

        try
        {
            anchor.Show();
            if (plan.ActivateAnchor)
            {
                anchor.Activate();
            }

            dialog.Owner = anchor;
            return dialog.ShowDialog();
        }
        finally
        {
            anchor.Close();
            _restoreDesktopLayerZOrder();
        }
    }

    public void ShowModeless(Window window)
    {
        var plan = PrimaryDialogPresentationPolicy.CreateModelessPlan();
        PrepareWindow(window, plan);
        var anchor = CreateAnchorWindow();
        var anchorClosed = false;

        void CloseAnchor()
        {
            if (anchorClosed)
            {
                return;
            }

            anchorClosed = true;
            anchor.Close();
            _restoreDesktopLayerZOrder();
        }

        window.Closed += (_, _) => CloseAnchor();
        try
        {
            anchor.Show();
            if (plan.ActivateAnchor)
            {
                anchor.Activate();
            }

            window.Owner = anchor;
            window.Show();
        }
        catch
        {
            CloseAnchor();
            throw;
        }
    }

    public MessageBoxResult ShowMessageBox(
        string message,
        string caption,
        MessageBoxButton buttons,
        MessageBoxImage icon,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var anchor = CreateAnchorWindow();
        try
        {
            anchor.Show();
            anchor.Activate();
            return System.Windows.MessageBox.Show(anchor, message, caption, buttons, icon, defaultResult);
        }
        finally
        {
            anchor.Close();
            _restoreDesktopLayerZOrder();
        }
    }

    public bool? ShowOpenFileDialog(Microsoft.Win32.OpenFileDialog dialog)
    {
        var anchor = CreateAnchorWindow();
        try
        {
            anchor.Show();
            anchor.Activate();
            return dialog.ShowDialog(anchor);
        }
        finally
        {
            anchor.Close();
            _restoreDesktopLayerZOrder();
        }
    }

    private void PrepareWindow(Window window, PrimaryDialogPresentationPlan plan)
    {
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        PlaceOnPrimary(window);

        EventHandler? rendered = null;
        rendered = (_, _) =>
        {
            window.ContentRendered -= rendered;
            PlaceOnPrimary(window);
            if (!plan.ActivatePresentedWindowAfterContentRendered)
            {
                return;
            }

            _ = window.Dispatcher.BeginInvoke(
                () => ActivateAndFocus(window, plan),
                DispatcherPriority.Input);
        };
        window.ContentRendered += rendered;
    }

    private static void ActivateAndFocus(Window window, PrimaryDialogPresentationPlan plan)
    {
        if (!PrimaryDialogPresentationPolicy.ShouldApplyInitialFocus(
                window.IsVisible,
                window.Dispatcher.HasShutdownStarted || window.Dispatcher.HasShutdownFinished))
        {
            return;
        }

        window.Activate();
        if (window is IInitialDialogFocusTarget focusTarget)
        {
            focusTarget.ApplyInitialFocus(plan.SelectAllInitialText);
        }
    }

    private Window CreateAnchorWindow()
    {
        var anchor = new Window
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = true,
            AllowsTransparency = true,
            Opacity = 0,
            Width = 1,
            Height = 1
        };
        PlaceOnPrimary(anchor);
        return anchor;
    }

    private void PlaceOnPrimary(Window window)
    {
        var layout = _layoutProvider();
        var placement = ScreenPlacementService.CenterInPrimary(
            ResolvePlacementWidth(window),
            ResolvePlacementHeight(window),
            layout);
        var origin = _hostOriginProvider();
        window.Left = origin.Left + placement.X;
        window.Top = origin.Top + placement.Y;
    }

    private static double ResolvePlacementWidth(Window window) =>
        GetFinitePositive(window.ActualWidth) ??
        GetFinitePositive(window.Width) ??
        GetFinitePositive(window.MinWidth) ??
        360;

    private static double ResolvePlacementHeight(Window window) =>
        GetFinitePositive(window.ActualHeight) ??
        GetFinitePositive(window.Height) ??
        GetFinitePositive(window.MinHeight) ??
        240;

    private static double? GetFinitePositive(double value) =>
        double.IsFinite(value) && value > 0 ? value : null;
}
