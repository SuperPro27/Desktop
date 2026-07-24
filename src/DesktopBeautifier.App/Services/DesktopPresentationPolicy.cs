namespace DesktopBeautifier.Services;

public sealed record DesktopPresentationState(
    bool ShowVirtualDesktop,
    bool ShowNativeDesktopIcons);

public static class DesktopPresentationPolicy
{
    public static DesktopPresentationState Resolve(
        bool virtualDesktopRequested,
        bool nativeIconsHidden)
    {
        var showVirtualDesktop = virtualDesktopRequested && nativeIconsHidden;
        return new DesktopPresentationState(
            showVirtualDesktop,
            ShowNativeDesktopIcons: !showVirtualDesktop);
    }
}
