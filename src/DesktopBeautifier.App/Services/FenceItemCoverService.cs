using System.IO;

namespace DesktopBeautifier.Services;

public static class FenceItemCoverService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".bmp",
        ".ico"
    };

    public static bool IsSupportedCoverPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        return SupportedExtensions.Contains(Path.GetExtension(path));
    }

    public static bool CanUseCoverPath(string? path)
    {
        return IsSupportedCoverPath(path) && File.Exists(path);
    }
}
