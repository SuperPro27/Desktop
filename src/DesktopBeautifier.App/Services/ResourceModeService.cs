using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class ResourceModeService
{
    public void ApplyLowResourceMode(ThemeConfig theme)
    {
        theme.LowResourceMode = true;
        theme.BlurEnabled = false;
        theme.Opacity = Math.Max(theme.Opacity, 0.82);
        theme.CornerRadius = Math.Min(theme.CornerRadius, 10);
        theme.BorderOpacity = Math.Min(theme.BorderOpacity, 0.22);
        theme.HeaderOpacity = Math.Min(theme.HeaderOpacity, 0.18);
    }
}
