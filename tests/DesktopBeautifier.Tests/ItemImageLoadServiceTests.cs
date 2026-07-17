using System.Collections.Concurrent;
using System.Threading;
using DesktopBeautifier.Converters;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ItemImageLoadServiceTests
{
    [Fact]
    public void StillMatchesItem_UsesShellIdentityWhenPresent()
    {
        var item = new FenceItemConfig
        {
            Path = @"C:\Desktop\display-name.lnk",
            ShellIdentity = @"C:\Users\Public\Desktop\display-name.lnk"
        };
        var request = new ItemImageLoadRequest(item, item.ShellIdentity, null, "grid");

        Assert.True(request.StillMatchesItem());

        item.ShellIdentity = @"C:\Users\Public\Desktop\renamed.lnk";
        Assert.False(request.StillMatchesItem());
    }

    [Fact]
    public void CreateSchedule_LowResourceModeKeepsEveryRequestAndUsesSingleWorker()
    {
        var requests = Enumerable.Range(0, 40)
            .Select(index =>
            {
                var item = new FenceItemConfig { Path = $"C:/test/item-{index}.lnk" };
                return new ItemImageLoadRequest(item, item.Path, null, "grid");
            })
            .ToList();

        var schedule = ItemImageLoadPolicy.CreateSchedule(
            requests,
            lowResourceMode: true,
            availableWorkerCount: 4);

        Assert.Equal(40, schedule.Requests.Count);
        Assert.Equal(requests, schedule.Requests);
        Assert.Equal(1, schedule.MaxConcurrency);
    }

    [Fact]
    public async Task LoadAsync_MissingItemCompletesWithFallbackWithoutThrowing()
    {
        var item = new FenceItemConfig { Path = "C:/missing/item-does-not-exist.lnk" };
        var request = new ItemImageLoadRequest(item, item.Path, null, "grid");
        var callbacks = new List<(ItemImageLoadRequest Request, object? Source)>();

        using var service = new ItemImageLoadService();
        await service.LoadAsync(
            [request],
            lowResourceMode: true,
            (completed, source) => callbacks.Add((completed, source)));

        var callback = Assert.Single(callbacks);
        Assert.Same(request, callback.Request);
        Assert.NotNull(callback.Source);
        Assert.Equal(256, PathIconConverter.CacheCapacity);
        Assert.Equal(128, FenceItemImageConverter.CoverCacheCapacity);
    }

    [Fact]
    public async Task LoadAsync_ResolverRunsOnStaThread()
    {
        ApartmentState? apartmentState = null;
        using var service = new ItemImageLoadService(
            workerCount: 1,
            resolver: _ =>
            {
                apartmentState = Thread.CurrentThread.GetApartmentState();
                return PathIconConverter.FallbackImageSource;
            });

        var item = new FenceItemConfig { Path = "C:/test/item.lnk" };
        await service.LoadAsync(
            [new ItemImageLoadRequest(item, item.Path, null, "grid")],
            lowResourceMode: true,
            (_, _) => { });

        Assert.Equal(ApartmentState.STA, apartmentState);
    }

    [Fact]
    public async Task LoadAsync_WhenOneResolverThrows_CompletesEveryRequestWithFallback()
    {
        var failedItem = new FenceItemConfig { Path = "C:/test/failed.lnk" };
        var validItem = new FenceItemConfig { Path = "C:/test/valid.lnk" };
        var callbacks = new ConcurrentBag<(ItemImageLoadRequest Request, object? Source)>();
        using var service = new ItemImageLoadService(
            workerCount: 2,
            resolver: request => request.Path == failedItem.Path
                ? throw new InvalidOperationException("模拟 Shell 图标解析失败")
                : PathIconConverter.FallbackImageSource);

        await service.LoadAsync(
            [
                new ItemImageLoadRequest(failedItem, failedItem.Path, null, "grid"),
                new ItemImageLoadRequest(validItem, validItem.Path, null, "grid")
            ],
            lowResourceMode: false,
            (request, source) => callbacks.Add((request, source)));

        Assert.Equal(2, callbacks.Count);
        Assert.All(callbacks, callback => Assert.NotNull(callback.Source));
    }
}
