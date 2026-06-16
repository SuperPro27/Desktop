using System.IO;

namespace DesktopBeautifier.Models;

public static class DesktopItemNames
{
    public static string FromPath(string path)
    {
        var fileName = Path.GetFileName(path);
        return string.Equals(Path.GetExtension(fileName), ".lnk", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(fileName)
            : fileName;
    }
}
