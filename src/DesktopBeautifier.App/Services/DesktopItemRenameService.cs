using System.IO;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed record DesktopItemRenameResult(
    bool Succeeded,
    string NewPath,
    string DisplayName,
    string? ErrorMessage);

public static class DesktopItemRenameService
{
    public static DesktopItemRenameResult TryRename(string path, string requestedName)
    {
        var trimmedName = requestedName.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            return new DesktopItemRenameResult(false, path, DesktopItemNames.FromPath(path), "名称不能为空。");
        }

        if (trimmedName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return new DesktopItemRenameResult(false, path, DesktopItemNames.FromPath(path), "名称包含 Windows 不允许的字符。");
        }

        var targetPath = BuildTargetPath(path, trimmedName);
        if (string.Equals(path, targetPath, StringComparison.OrdinalIgnoreCase))
        {
            return new DesktopItemRenameResult(false, path, DesktopItemNames.FromPath(path), null);
        }

        if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            return new DesktopItemRenameResult(false, path, DesktopItemNames.FromPath(path), "同名项目已存在。");
        }

        if (File.Exists(path))
        {
            File.Move(path, targetPath);
        }
        else if (Directory.Exists(path))
        {
            Directory.Move(path, targetPath);
        }
        else
        {
            return new DesktopItemRenameResult(false, path, DesktopItemNames.FromPath(path), "原文件不存在。");
        }

        return new DesktopItemRenameResult(true, targetPath, DesktopItemNames.FromPath(targetPath), null);
    }

    public static string BuildTargetPath(string path, string requestedName)
    {
        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var extension = Path.GetExtension(path);
        var targetName = ShouldPreserveHiddenExtension(extension) &&
            !requestedName.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
                ? requestedName + extension
                : requestedName;
        return Path.Combine(directory, targetName);
    }

    private static bool ShouldPreserveHiddenExtension(string extension)
    {
        return string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".url", StringComparison.OrdinalIgnoreCase);
    }
}
