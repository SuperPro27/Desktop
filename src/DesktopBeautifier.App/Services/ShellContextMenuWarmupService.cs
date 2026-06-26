using System.IO;
using System.Threading;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class ShellContextMenuWarmupService
{
    private readonly ShellContextMenuService _shellContextMenu;
    private int _started;

    public ShellContextMenuWarmupService(ShellContextMenuService shellContextMenu)
    {
        _shellContextMenu = shellContextMenu;
    }

    public void Start(IEnumerable<FenceItemConfig> desktopItems, IEnumerable<FenceConfig> fences)
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        var warmupPath = SelectWarmupPath(desktopItems, fences);
        if (string.IsNullOrWhiteSpace(warmupPath))
        {
            _shellContextMenu.MarkWarm();
            return;
        }

        var thread = new Thread(() =>
        {
            try
            {
                _shellContextMenu.WarmUp(warmupPath);
            }
            finally
            {
                _shellContextMenu.MarkWarm();
            }
        })
        {
            IsBackground = true,
            Name = "DesktopBeautifier Shell menu warmup"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public static string? SelectWarmupPath(IEnumerable<FenceItemConfig> desktopItems, IEnumerable<FenceConfig> fences)
    {
        return desktopItems
            .Select(item => item.Path)
            .Concat(fences.SelectMany(fence => fence.Items).Select(item => item.Path))
            .FirstOrDefault(PathExists);
    }

    private static bool PathExists(string path)
    {
        return File.Exists(path) || Directory.Exists(path);
    }
}
