namespace DesktopBeautifier.Services;

public sealed record ItemImageLoadSchedule(
    IReadOnlyList<ItemImageLoadRequest> Requests,
    int MaxConcurrency);

public static class ItemImageLoadPolicy
{
    public static ItemImageLoadSchedule CreateSchedule(
        IReadOnlyList<ItemImageLoadRequest> requests,
        bool lowResourceMode,
        int availableWorkerCount)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentOutOfRangeException.ThrowIfLessThan(availableWorkerCount, 1);

        return new ItemImageLoadSchedule(
            requests,
            lowResourceMode ? 1 : availableWorkerCount);
    }
}
