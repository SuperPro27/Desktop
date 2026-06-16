using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DebouncedActionTests
{
    [Fact]
    public async Task TriggerAsync_MergesRapidCalls()
    {
        var count = 0;
        var debounced = new DebouncedAction(TimeSpan.FromMilliseconds(40), () =>
        {
            Interlocked.Increment(ref count);
            return Task.CompletedTask;
        });

        debounced.Trigger();
        debounced.Trigger();
        debounced.Trigger();
        await Task.Delay(150);

        Assert.Equal(1, count);
    }
}
