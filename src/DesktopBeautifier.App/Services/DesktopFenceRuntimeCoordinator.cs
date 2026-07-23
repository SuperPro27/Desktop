namespace DesktopBeautifier.Services;

public enum DesktopFenceRuntimeState
{
    WaitingForExplorer,
    Connecting,
    Applying,
    Reconciling,
    Ready,
    Recovering,
    CircuitOpen
}

public sealed class DesktopFenceRuntimeCoordinator
{
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromMilliseconds(500),
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5)
    ];

    private readonly Func<DateTimeOffset> _clock;
    private readonly int _failureLimit;
    private readonly TimeSpan _circuitCooldown;
    private string? _lastSnapshotFingerprint;
    private int _stableSnapshotCount;
    private int _retryIndex;
    private int _failureCount;
    private DateTimeOffset _nextAttemptAt;
    private DateTimeOffset _circuitOpenUntil;
    private bool _failOpenRestoreIssued;

    public DesktopFenceRuntimeCoordinator(
        Func<DateTimeOffset>? clock = null,
        int failureLimit = 3,
        TimeSpan? circuitCooldown = null)
    {
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _failureLimit = Math.Max(1, failureLimit);
        _circuitCooldown = circuitCooldown ?? TimeSpan.FromSeconds(10);
    }

    public DesktopFenceRuntimeState State { get; private set; } = DesktopFenceRuntimeState.WaitingForExplorer;
    public long ExplorerInstanceId { get; private set; }
    public int FailureCount => _failureCount;
    public int ConnectionAttemptCount { get; private set; }
    public bool IsReady => State == DesktopFenceRuntimeState.Ready;
    public bool HasStableExplorer => ExplorerInstanceId > 0 && _stableSnapshotCount >= 2;

    public bool ObserveExplorer(long explorerInstanceId, string? snapshotFingerprint)
    {
        var changed = explorerInstanceId != ExplorerInstanceId;
        if (changed)
        {
            ExplorerInstanceId = explorerInstanceId;
            ResetForExplorerChange();
        }

        if (explorerInstanceId <= 0 || string.IsNullOrWhiteSpace(snapshotFingerprint))
        {
            _lastSnapshotFingerprint = null;
            _stableSnapshotCount = 0;
            if (State != DesktopFenceRuntimeState.Connecting)
            {
                State = DesktopFenceRuntimeState.WaitingForExplorer;
            }
            return changed;
        }

        if (string.Equals(_lastSnapshotFingerprint, snapshotFingerprint, StringComparison.Ordinal))
        {
            _stableSnapshotCount = Math.Min(2, _stableSnapshotCount + 1);
        }
        else
        {
            _lastSnapshotFingerprint = snapshotFingerprint;
            if (State is not (DesktopFenceRuntimeState.Ready or DesktopFenceRuntimeState.Applying or DesktopFenceRuntimeState.Reconciling))
            {
                _stableSnapshotCount = 1;
            }
        }

        return changed;
    }

    public bool TryBeginConnect()
    {
        if (!HasStableExplorer ||
            State is DesktopFenceRuntimeState.Connecting or DesktopFenceRuntimeState.Applying or DesktopFenceRuntimeState.Reconciling or DesktopFenceRuntimeState.Ready ||
            _clock() < _nextAttemptAt)
        {
            return false;
        }

        if (State == DesktopFenceRuntimeState.CircuitOpen && _clock() < _circuitOpenUntil)
        {
            return false;
        }

        State = DesktopFenceRuntimeState.Connecting;
        ConnectionAttemptCount++;
        return true;
    }

    public void CompleteConnect(bool succeeded)
    {
        if (succeeded)
        {
            _retryIndex = 0;
            _nextAttemptAt = DateTimeOffset.MinValue;
            State = DesktopFenceRuntimeState.Applying;
            return;
        }

        ScheduleReconnect();
    }

    public bool TryBeginApply()
    {
        if (!HasStableExplorer || State == DesktopFenceRuntimeState.Connecting)
        {
            return false;
        }

        if (State == DesktopFenceRuntimeState.CircuitOpen)
        {
            if (_clock() < _circuitOpenUntil)
            {
                return false;
            }

            State = DesktopFenceRuntimeState.Applying;
        }

        return State is DesktopFenceRuntimeState.Applying or DesktopFenceRuntimeState.Ready;
    }

    public void CompleteApply(bool succeeded)
    {
        if (succeeded)
        {
            _failureCount = 0;
            _failOpenRestoreIssued = false;
            State = DesktopFenceRuntimeState.Ready;
            return;
        }

        _failureCount++;
        State = _failureCount >= _failureLimit
            ? DesktopFenceRuntimeState.CircuitOpen
            : DesktopFenceRuntimeState.Applying;
        if (State == DesktopFenceRuntimeState.CircuitOpen)
        {
            _circuitOpenUntil = _clock() + _circuitCooldown;
        }
    }

    public void MarkReconciling()
    {
        if (State is DesktopFenceRuntimeState.Ready or DesktopFenceRuntimeState.Applying)
        {
            State = DesktopFenceRuntimeState.Reconciling;
        }
    }

    public void CompleteReconcile(bool succeeded)
    {
        if (succeeded)
        {
            State = DesktopFenceRuntimeState.Ready;
            return;
        }

        CompleteApply(false);
    }

    public void MarkDisconnected()
    {
        State = DesktopFenceRuntimeState.Recovering;
        _nextAttemptAt = _clock();
        _stableSnapshotCount = 0;
        _lastSnapshotFingerprint = null;
        _failOpenRestoreIssued = false;
    }

    public bool TryBeginFailOpenRestore()
    {
        if (_failOpenRestoreIssued)
        {
            return false;
        }

        _failOpenRestoreIssued = true;
        return true;
    }

    private void ResetForExplorerChange()
    {
        _lastSnapshotFingerprint = null;
        _stableSnapshotCount = 0;
        _retryIndex = 0;
        _failureCount = 0;
        _nextAttemptAt = DateTimeOffset.MinValue;
        _circuitOpenUntil = DateTimeOffset.MinValue;
        _failOpenRestoreIssued = false;
        State = DesktopFenceRuntimeState.WaitingForExplorer;
    }

    private void ScheduleReconnect()
    {
        var delay = RetryDelays[Math.Min(_retryIndex, RetryDelays.Length - 1)];
        _retryIndex = Math.Min(_retryIndex + 1, RetryDelays.Length - 1);
        _nextAttemptAt = _clock() + delay;
        State = DesktopFenceRuntimeState.WaitingForExplorer;
    }
}
