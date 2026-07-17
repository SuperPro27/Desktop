using System.Collections.Concurrent;
using System.Windows.Media;
using DesktopBeautifier.Converters;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed record ItemImageLoadRequest(
    FenceItemConfig Item,
    string Path,
    string? CoverImagePath,
    string? ViewMode)
{
    public bool StillMatchesItem()
    {
        var currentShellTarget = string.IsNullOrWhiteSpace(Item.ShellIdentity)
            ? Item.Path
            : Item.ShellIdentity;
        return string.Equals(currentShellTarget, Path, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Item.CoverImagePath, CoverImagePath, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class ItemImageLoadService : IDisposable
{
    private const int DefaultWorkerCount = 4;
    private readonly BlockingCollection<ImageLoadWorkItem> _workItems = new();
    private readonly Func<ItemImageLoadRequest, ImageSource?> _resolver;
    private readonly Thread[] _workers;
    private int _disposed;

    public ItemImageLoadService(
        int workerCount = DefaultWorkerCount,
        Func<ItemImageLoadRequest, ImageSource?>? resolver = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workerCount, 1);

        _resolver = resolver ?? (request => FenceItemImageConverter.ResolveImageSource(
            request.CoverImagePath,
            request.Path,
            request.ViewMode));
        _workers = Enumerable.Range(1, workerCount)
            .Select(CreateWorker)
            .ToArray();

        foreach (var worker in _workers)
        {
            worker.Start();
        }
    }

    public async Task LoadAsync(
        IEnumerable<ItemImageLoadRequest> requests,
        bool lowResourceMode,
        Action<ItemImageLoadRequest, ImageSource?> onLoaded,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var requestList = requests as IReadOnlyList<ItemImageLoadRequest> ?? requests.ToList();
        var schedule = ItemImageLoadPolicy.CreateSchedule(
            requestList,
            lowResourceMode,
            _workers.Length);
        using var gate = new SemaphoreSlim(schedule.MaxConcurrency, schedule.MaxConcurrency);
        var tasks = schedule.Requests.Select(async request =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var source = await ResolveOnStaThreadAsync(request, cancellationToken).ConfigureAwait(false);
                onLoaded(request, source);
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _workItems.CompleteAdding();
        while (_workItems.TryTake(out var pending))
        {
            pending.Completion.TrySetCanceled();
        }

        var allWorkersStopped = true;
        foreach (var worker in _workers)
        {
            allWorkersStopped &= worker.Join(TimeSpan.FromSeconds(1));
        }

        if (allWorkersStopped)
        {
            _workItems.Dispose();
        }
    }

    private Thread CreateWorker(int index)
    {
        var worker = new Thread(ProcessWorkItems)
        {
            IsBackground = true,
            Name = $"DesktopBeautifier 图标加载 {index}"
        };
        worker.SetApartmentState(ApartmentState.STA);
        return worker;
    }

    private void ProcessWorkItems()
    {
        foreach (var workItem in _workItems.GetConsumingEnumerable())
        {
            if (workItem.Completion.Task.IsCanceled)
            {
                continue;
            }

            try
            {
                var source = _resolver(workItem.Request) ?? PathIconConverter.FallbackImageSource;
                workItem.Completion.TrySetResult(source);
            }
            catch (Exception)
            {
                workItem.Completion.TrySetResult(PathIconConverter.FallbackImageSource);
            }
        }
    }

    private async Task<ImageSource?> ResolveOnStaThreadAsync(
        ItemImageLoadRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var completion = new TaskCompletionSource<ImageSource?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(
            () => completion.TrySetCanceled(cancellationToken));

        try
        {
            _workItems.Add(new ImageLoadWorkItem(request, completion), cancellationToken);
        }
        catch (InvalidOperationException)
        {
            throw new ObjectDisposedException(nameof(ItemImageLoadService));
        }

        return await completion.Task.ConfigureAwait(false);
    }

    private sealed record ImageLoadWorkItem(
        ItemImageLoadRequest Request,
        TaskCompletionSource<ImageSource?> Completion);
}
