using System.IO;

namespace DesktopBeautifier.Models;

public static class DesktopItemNames
{
    public static string FromPath(string path)
    {
        var fileName = Path.GetFileName(path);
        return IsShortcutExtension(Path.GetExtension(fileName))
            ? Path.GetFileNameWithoutExtension(fileName)
            : fileName;
    }

    private static bool IsShortcutExtension(string extension)
    {
        return string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".url", StringComparison.OrdinalIgnoreCase);
    }
}
