using System.IO;

namespace DesktopBeautifier.Services;

public static class DesktopFilePasteService
{
    public static IReadOnlyList<string> PasteFiles(IEnumerable<string> sourcePaths, string targetDirectory, bool move)
    {
        Directory.CreateDirectory(targetDirectory);
        var pastedPaths = new List<string>();

        foreach (var sourcePath in sourcePaths)
        {
            if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
            {
                continue;
            }

            var targetPath = BuildAvailablePath(sourcePath, targetDirectory);
            if (move)
            {
                Move(sourcePath, targetPath);
            }
            else
            {
                Copy(sourcePath, targetPath);
            }

            pastedPaths.Add(targetPath);
        }

        return pastedPaths;
    }

    public static string BuildAvailablePath(string sourcePath, string targetDirectory)
    {
        var fileName = Path.GetFileName(sourcePath);
        var targetPath = Path.Combine(targetDirectory, fileName);
        if (!File.Exists(targetPath) && !Directory.Exists(targetPath))
        {
            return targetPath;
        }

        var extension = Path.GetExtension(fileName);
        var nameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);
        var copyPath = Path.Combine(targetDirectory, $"{nameWithoutExtension} - 副本{extension}");
        if (!File.Exists(copyPath) && !Directory.Exists(copyPath))
        {
            return copyPath;
        }

        for (var index = 2; ; index++)
        {
            var candidate = Path.Combine(targetDirectory, $"{nameWithoutExtension} - 副本 ({index}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    private static void Copy(string sourcePath, string targetPath)
    {
        if (File.Exists(sourcePath))
        {
            File.Copy(sourcePath, targetPath);
            return;
        }

        CopyDirectory(sourcePath, targetPath);
    }

    private static void Move(string sourcePath, string targetPath)
    {
        if (File.Exists(sourcePath))
        {
            File.Move(sourcePath, targetPath);
            return;
        }

        Directory.Move(sourcePath, targetPath);
    }

    private static void CopyDirectory(string sourceDirectory, string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);
        foreach (var file in Directory.EnumerateFiles(sourceDirectory))
        {
            File.Copy(file, Path.Combine(targetDirectory, Path.GetFileName(file)));
        }

        foreach (var childDirectory in Directory.EnumerateDirectories(sourceDirectory))
        {
            CopyDirectory(childDirectory, Path.Combine(targetDirectory, Path.GetFileName(childDirectory)));
        }
    }
}
