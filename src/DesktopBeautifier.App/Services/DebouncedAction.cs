namespace DesktopBeautifier.Services;

public sealed class DebouncedAction : IDisposable
{
    private readonly TimeSpan _delay;
    private readonly Func<Task> _action;
    private readonly object _gate = new();
    private CancellationTokenSource? _pending;

    public DebouncedAction(TimeSpan delay, Func<Task> action)
    {
        _delay = delay;
        _action = action;
    }

    public void Trigger()
    {
        CancellationTokenSource current;
        lock (_gate)
        {
            _pending?.Cancel();
            _pending?.Dispose();
            _pending = new CancellationTokenSource();
            current = _pending;
        }

        _ = RunAsync(current);
    }

    private async Task RunAsync(CancellationTokenSource source)
    {
        try
        {
            await Task.Delay(_delay, source.Token);
            await _action();
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _pending?.Cancel();
            _pending?.Dispose();
            _pending = null;
        }
    }
}
