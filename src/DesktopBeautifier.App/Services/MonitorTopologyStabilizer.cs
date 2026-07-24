namespace DesktopBeautifier.Services;

public sealed class MonitorTopologyStabilizer
{
    private readonly IMonitorTopologyProvider _provider;
    private readonly TimeSpan _sampleInterval;
    private readonly TimeSpan _timeout;
    private readonly int _requiredConsecutiveSamples;

    public MonitorTopologyStabilizer(
        IMonitorTopologyProvider provider,
        TimeSpan? sampleInterval = null,
        TimeSpan? timeout = null,
        int requiredConsecutiveSamples = 3)
    {
        _provider = provider;
        _sampleInterval = sampleInterval ?? TimeSpan.FromMilliseconds(250);
        _timeout = timeout ?? TimeSpan.FromSeconds(2);
        _requiredConsecutiveSamples = Math.Max(1, requiredConsecutiveSamples);
    }

    public async Task<DesktopLayout> GetStableSnapshotAsync(
        int expectedMonitorCount = 0,
        CancellationToken cancellationToken = default)
    {
        var started = DateTime.UtcNow;
        DesktopLayout? last = null;
        DesktopLayout? lastComplete = null;
        var consecutive = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = _provider.GetSnapshot();
            if (current.WorkAreas.Count >= Math.Max(1, expectedMonitorCount))
            {
                lastComplete = current;
            }

            if (last is not null && AreEquivalent(last, current))
            {
                consecutive++;
            }
            else
            {
                last = current;
                consecutive = 1;
            }

            if (consecutive >= _requiredConsecutiveSamples &&
                current.WorkAreas.Count >= Math.Max(1, expectedMonitorCount))
            {
                return current;
            }

            if (DateTime.UtcNow - started >= _timeout)
            {
                return lastComplete ?? current;
            }

            await Task.Delay(_sampleInterval, cancellationToken);
        }
    }

    public static bool AreEquivalent(DesktopLayout left, DesktopLayout right)
    {
        if (!string.Equals(
                left.PrimaryMonitorId,
                right.PrimaryMonitorId,
                StringComparison.OrdinalIgnoreCase) ||
            left.WorkAreas.Count != right.WorkAreas.Count)
        {
            return false;
        }

        var leftAreas = left.WorkAreas.OrderBy(area => area.MonitorId, StringComparer.OrdinalIgnoreCase);
        var rightAreas = right.WorkAreas.OrderBy(area => area.MonitorId, StringComparer.OrdinalIgnoreCase);
        return leftAreas.Zip(rightAreas).All(pair =>
            string.Equals(pair.First.MonitorId, pair.Second.MonitorId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(
                pair.First.RuntimeDeviceName,
                pair.Second.RuntimeDeviceName,
                StringComparison.OrdinalIgnoreCase) &&
            pair.First.IsPrimary == pair.Second.IsPrimary &&
            NearlyEqual(pair.First.X, pair.Second.X) &&
            NearlyEqual(pair.First.Y, pair.Second.Y) &&
            NearlyEqual(pair.First.Width, pair.Second.Width) &&
            NearlyEqual(pair.First.Height, pair.Second.Height) &&
            NearlyEqual(pair.First.DpiScale, pair.Second.DpiScale));
    }

    private static bool NearlyEqual(double left, double right)
    {
        return Math.Abs(left - right) < 0.01;
    }
}
