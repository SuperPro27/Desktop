using System.IO;

namespace DesktopBeautifier.Services;

public sealed class DesktopFolderWatcher : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly DebouncedAction _debouncedSync;

    public DesktopFolderWatcher(IReadOnlyList<string> directories, TimeSpan debounceDelay, Func<Task> sync)
    {
        _debouncedSync = new DebouncedAction(debounceDelay, sync);

        foreach (var directory in directories.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var watcher = new FileSystemWatcher(directory)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName |
                    NotifyFilters.DirectoryName |
                    NotifyFilters.LastWrite |
                    NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            watcher.Created += OnChanged;
            watcher.Deleted += OnChanged;
            watcher.Changed += OnChanged;
            watcher.Renamed += OnRenamed;
            _watchers.Add(watcher);
        }
    }

    public static DesktopFolderWatcher CreateDefault(Func<Task> sync)
    {
        var userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        return new DesktopFolderWatcher([userDesktop, publicDesktop], TimeSpan.FromMilliseconds(300), sync);
    }

    public void NotifyChanged()
    {
        _debouncedSync.Trigger();
    }

    public void Dispose()
    {
        foreach (var watcher in _watchers)
        {
            watcher.Created -= OnChanged;
            watcher.Deleted -= OnChanged;
            watcher.Changed -= OnChanged;
            watcher.Renamed -= OnRenamed;
            watcher.Dispose();
        }

        _watchers.Clear();
        _debouncedSync.Dispose();
    }

    private void OnChanged(object sender, FileSystemEventArgs e)
    {
        NotifyChanged();
    }

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        NotifyChanged();
    }
}
