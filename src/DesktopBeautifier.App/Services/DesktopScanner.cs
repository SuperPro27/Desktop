using System.IO;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class DesktopScanner
{
    private readonly IReadOnlyList<string> _directories;
    private readonly IShellItemResolver _shellItemResolver;

    public DesktopScanner(
        IReadOnlyList<string> directories,
        IShellItemResolver? shellItemResolver = null)
    {
        _directories = directories;
        _shellItemResolver = shellItemResolver ?? new ShellItemResolver();
    }

    public static DesktopScanner CreateDefault()
    {
        var userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        return new DesktopScanner([userDesktop, publicDesktop]);
    }

    public IEnumerable<FenceItemConfig> Scan()
    {
        foreach (var directory in _directories.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                var identity = _shellItemResolver.Normalize(ShellItemIdentity.FromFileSystemPath(path));
                yield return new FenceItemConfig
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Kind = Directory.Exists(path) ? "folder" : "file",
                    Path = path,
                    ShellIdentity = identity,
                    DisplayName = DesktopItemNames.FromPath(path)
                };
            }
        }
    }

    public Task<DesktopScanResult> ScanAsync(
        IEnumerable<string>? knownPaths = null,
        CancellationToken cancellationToken = default)
    {
        var paths = knownPaths?.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var items = Scan().ToList();
            var existingPaths = paths
                .Where(path => File.Exists(path) || Directory.Exists(path))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            return new DesktopScanResult(items, existingPaths);
        }, cancellationToken);
    }
}

public sealed record DesktopScanResult(
    IReadOnlyList<FenceItemConfig> Items,
    IReadOnlySet<string> ExistingKnownPaths);
