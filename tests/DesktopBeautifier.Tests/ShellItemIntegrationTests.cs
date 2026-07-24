using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellItemIntegrationTests
{
    [Theory]
    [InlineData("ordinary.txt", false)]
    [InlineData("shortcut.lnk", false)]
    [InlineData("website.url", false)]
    [InlineData("folder", true)]
    public void Resolver_ResolvesFileSystemBackedDesktopTypes(string name, bool directory)
    {
        var root = Path.Combine(Path.GetTempPath(), "DesktopBeautifier.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, name);
        try
        {
            if (directory)
            {
                Directory.CreateDirectory(path);
            }
            else
            {
                File.WriteAllText(path, name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
                    ? "[InternetShortcut]\r\nURL=https://example.com/\r\n"
                    : "test");
            }

            var resolver = new ShellItemResolver();
            var result = resolver.TryResolve(ShellItemIdentity.FromFileSystemPath(path), out var resolved);

            Assert.True(result);
            Assert.NotNull(resolved);
            using (resolved)
            {
                Assert.False(resolved.Pidl.IsInvalid);
                Assert.False(string.IsNullOrWhiteSpace(resolved.Identity.ParsingName));
            }
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("shortcut.lnk", "renamed", "renamed.lnk")]
    [InlineData("website.url", "renamed", "renamed.url")]
    public void Rename_UsesShellAndPreservesShortcutExtension(
        string sourceName,
        string requestedName,
        string expectedName)
    {
        var root = Path.Combine(Path.GetTempPath(), "DesktopBeautifier.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var sourcePath = Path.Combine(root, sourceName);
        File.WriteAllText(sourcePath, "test");
        try
        {
            var service = new ShellItemCommandService();

            var result = service.Rename(
                ShellItemIdentity.FromFileSystemPath(sourcePath),
                requestedName);

            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.True(
                File.Exists(Path.Combine(root, expectedName)),
                string.Join(", ", Directory.EnumerateFileSystemEntries(root).Select(Path.GetFileName)));
            Assert.Equal(expectedName, Path.GetFileName(result.Identity.FileSystemPath));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
