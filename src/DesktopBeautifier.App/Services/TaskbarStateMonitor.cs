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
        Stop();
        _timer.Tick -= OnTick;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        Refresh(force: false);
    }

    public void Refresh(bool force)
    {
        TaskbarDynamicState state;
        try
        {
            state = _detectState();
        }
        catch
        {
            state = new TaskbarDynamicState();
        }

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
