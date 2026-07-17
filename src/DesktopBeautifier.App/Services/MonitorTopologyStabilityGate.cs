namespace DesktopBeautifier.Services;

public sealed class MonitorTopologyStabilityGate
{
    private readonly Func<DateTimeOffset> _clock;
    private readonly int _requiredObservations;
    private readonly TimeSpan _requiredDuration;
    private string? _fingerprint;
    private int _observations;
    private DateTimeOffset _firstObservedAt;

    public MonitorTopologyStabilityGate(
        Func<DateTimeOffset>? clock = null,
        int requiredObservations = 3,
        TimeSpan? requiredDuration = null)
    {
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _requiredObservations = Math.Max(1, requiredObservations);
        _requiredDuration = requiredDuration ?? TimeSpan.FromSeconds(5);
    }

    public bool Observe(DesktopLayout layout)
    {
        var fingerprint = CreateFingerprint(layout);
        var now = _clock();
        if (!string.Equals(_fingerprint, fingerprint, StringComparison.Ordinal))
        {
            _fingerprint = fingerprint;
            _observations = 1;
            _firstObservedAt = now;
            return false;
        }

        _observations++;
        return _observations >= _requiredObservations && now - _firstObservedAt >= _requiredDuration;
    }

    public static string CreateFingerprint(DesktopLayout layout) => string.Join(
        "|",
        layout.WorkAreas
            .OrderBy(area => area.MonitorId, StringComparer.OrdinalIgnoreCase)
            .Select(area => string.Join(
                ":",
                area.MonitorId,
                area.IsPrimary,
                Math.Round(area.X, 2),
                Math.Round(area.Y, 2),
                Math.Round(area.Width, 2),
                Math.Round(area.Height, 2),
                Math.Round(area.DpiScale, 3))));
}
