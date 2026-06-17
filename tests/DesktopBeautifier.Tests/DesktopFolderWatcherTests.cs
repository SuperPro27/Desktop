using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopFolderWatcherTests
{
    [Fact]
    public async Task NotifyChanged_DebouncesMultipleRequests()
    {
        var syncCount = 0;
        using var watcher = new DesktopFolderWatcher(
            [Path.GetTempPath()],
            TimeSpan.FromMilliseconds(40),
            () =>
            {
                syncCount++;
                return Task.CompletedTask;
            });

        watcher.NotifyChanged();
        watcher.NotifyChanged();
        watcher.NotifyChanged();
        await WaitUntilAsync(() => syncCount == 1);

        Assert.Equal(1, syncCount);
    }

    [Fact]
    public async Task Dispose_StopsPendingRequest()
    {
        var syncCount = 0;
        var watcher = new DesktopFolderWatcher(
            [Path.GetTempPath()],
            TimeSpan.FromMilliseconds(80),
            () =>
            {
                syncCount++;
                return Task.CompletedTask;
            });

        watcher.NotifyChanged();
        watcher.Dispose();
        await Task.Delay(140);

        Assert.Equal(0, syncCount);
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
}
