namespace DesktopBeautifier.Services;

public static class NativeFenceChromeHitTest
{
    public static bool IsInteractivePoint(
        IEnumerable<FenceBounds> fences,
        double x,
        double y,
        double headerHeight = 30,
        double resizeHandleSize = 20)
    {
        foreach (var fence in fences)
        {
            var insideHeader = x >= fence.X &&
                x <= fence.X + fence.Width &&
                y >= fence.Y &&
                y <= fence.Y + headerHeight;
            var insideResizeHandle = x >= fence.X + fence.Width - resizeHandleSize &&
                x <= fence.X + fence.Width &&
                y >= fence.Y + fence.Height - resizeHandleSize &&
                y <= fence.Y + fence.Height;
            if (insideHeader || insideResizeHandle)
            {
                return true;
            }
        }

        return false;
    }
}
