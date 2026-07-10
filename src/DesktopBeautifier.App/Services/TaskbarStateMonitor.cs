using System.Windows.Threading;

namespace DesktopBeautifier.Services;

public sealed class TaskbarStateMonitor : IDisposable
{
    private const int ForceRefreshTicks = 20;
    private readonly DispatcherTimer _timer;
    private readonly Func<TaskbarDynamicState> _detectState;
    private readonly Action<TaskbarDynamicState, bool> _onStateChanged;
    private TaskbarDynamicState? _lastState;
    private int _ticksSinceRefresh;
    private int _refreshInProgress;
    private int _forceRefreshRequested;
    private bool _disposed;

    public TaskbarStateMonitor(
        Action<TaskbarDynamicState, bool> onStateChanged,
        Func<TaskbarDynamicState>? detectState = null)
    {
        _onStateChanged = onStateChanged;
        _detectState = detectState ?? new TaskbarStateDetector().Detect;
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(750)
        };
        _timer.Tick += OnTick;
    }

    public void Start()
    {
        _lastState = null;
        _ticksSinceRefresh = ForceRefreshTicks;
        _timer.Start();
        Refresh(force: true);
    }

    public void Stop()
    {
        _timer.Stop();
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _timer.Tick -= OnTick;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        QueueBackgroundRefresh(force: false);
    }

    public void Refresh(bool force)
    {
        if (_disposed)
        {
            return;
        }

        TaskbarDynamicState state;
        try
        {
            state = _detectState();
        }
        catch
        {
            state = new TaskbarDynamicState();
        }

        ApplyDetectedState(state, force);
    }

    private void QueueBackgroundRefresh(bool force)
    {
        if (_disposed)
        {
            return;
        }

        if (force)
        {
            Interlocked.Exchange(ref _forceRefreshRequested, 1);
        }

        if (Interlocked.CompareExchange(ref _refreshInProgress, 1, 0) == 0)
        {
            _ = DetectInBackgroundAsync();
        }
    }

    private async Task DetectInBackgroundAsync()
    {
        TaskbarDynamicState state;
        try
        {
            state = await Task.Run(_detectState);
        }
        catch
        {
            state = new TaskbarDynamicState();
        }

        await _timer.Dispatcher.InvokeAsync(() => CompleteRefresh(state));
    }

    private void CompleteRefresh(TaskbarDynamicState state)
    {
        if (_disposed)
        {
            Interlocked.Exchange(ref _refreshInProgress, 0);
            return;
        }

        var force = Interlocked.Exchange(ref _forceRefreshRequested, 0) == 1;
        ApplyDetectedState(state, force);
        Interlocked.Exchange(ref _refreshInProgress, 0);
        if (Volatile.Read(ref _forceRefreshRequested) == 1)
        {
            QueueBackgroundRefresh(force: true);
        }
    }

    private void ApplyDetectedState(TaskbarDynamicState state, bool force)
    {
        _ticksSinceRefresh++;
        var shouldForceRefresh = force || _ticksSinceRefresh >= ForceRefreshTicks;
        if (shouldForceRefresh || _lastState != state)
        {
            _lastState = state;
            _ticksSinceRefresh = 0;
            _onStateChanged(state, shouldForceRefresh);
        }
    }
}
