using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopFolderWatcherTests
{
    [Fact]
    public async Task NotifyChanged_DebouncesMultipleRequests()
    {
        var syncCount = 0;
        var directory = CreateTempDirectory();

        try
        {
            using var watcher = new DesktopFolderWatcher(
                [directory],
                TimeSpan.FromMilliseconds(40),
                () =>
                {
                    Interlocked.Increment(ref syncCount);
                    return Task.CompletedTask;
                });

            watcher.NotifyChanged();
            watcher.NotifyChanged();
            watcher.NotifyChanged();
            await WaitUntilAsync(() => Volatile.Read(ref syncCount) >= 1);
            await Task.Delay(120);

            Assert.Equal(1, Volatile.Read(ref syncCount));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Dispose_StopsPendingRequest()
    {
        var syncCount = 0;
        var directory = CreateTempDirectory();

        try
        {
            var watcher = new DesktopFolderWatcher(
                [directory],
                TimeSpan.FromMilliseconds(80),
                () =>
                {
                    Interlocked.Increment(ref syncCount);
                    return Task.CompletedTask;
                });

            watcher.NotifyChanged();
            watcher.Dispose();
            await Task.Delay(140);

            Assert.Equal(0, Volatile.Read(ref syncCount));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(800);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DesktopBeautifierTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
