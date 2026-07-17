namespace DesktopBeautifier.Services;

/// <summary>
/// 定义桌面层之上用户发起窗口的激活、初始焦点和临时宿主生命周期。
/// </summary>
public readonly record struct PrimaryDialogPresentationPlan(
    bool ActivateAnchor,
    bool ActivatePresentedWindowAfterContentRendered,
    bool SelectAllInitialText,
    bool CloseAnchorWhenPresentedWindowCloses);

public static class PrimaryDialogPresentationPolicy
{
    public static PrimaryDialogPresentationPlan CreateModalPlan(bool selectAllInitialText) =>
        new(
            ActivateAnchor: true,
            ActivatePresentedWindowAfterContentRendered: true,
            SelectAllInitialText: selectAllInitialText,
            CloseAnchorWhenPresentedWindowCloses: true);

    public static PrimaryDialogPresentationPlan CreateModelessPlan() =>
        new(
            ActivateAnchor: true,
            ActivatePresentedWindowAfterContentRendered: true,
            SelectAllInitialText: false,
            CloseAnchorWhenPresentedWindowCloses: true);

    public static bool ShouldApplyInitialFocus(bool isVisible, bool isClosed) =>
        isVisible && !isClosed;
}
