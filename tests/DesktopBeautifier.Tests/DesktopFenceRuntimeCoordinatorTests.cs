using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopFenceRuntimeCoordinatorTests
{
    [Fact]
    public void ExplorerMustBeObservedStableTwiceBeforeConnecting()
    {
        var runtime = new DesktopFenceRuntimeCoordinator();

        runtime.ObserveExplorer(42, "items");
        Assert.False(runtime.TryBeginConnect());

        runtime.ObserveExplorer(42, "items");
        Assert.True(runtime.TryBeginConnect());
    }

    [Fact]
    public void ExplorerRestartRejectsOldReadyStateAndReconnects()
    {
        var runtime = ReadyRuntime();

        runtime.ObserveExplorer(43, "new-items");

        Assert.Equal(DesktopFenceRuntimeState.WaitingForExplorer, runtime.State);
        Assert.False(runtime.IsReady);
        Assert.Equal(43, runtime.ExplorerInstanceId);
    }

    [Fact]
    public void CircuitHalfOpensAfterCooldownAndFailOpenRunsOnce()
    {
        var now = DateTimeOffset.UtcNow;
        var runtime = ReadyRuntime(() => now);
        runtime.CompleteApply(false);
        runtime.CompleteApply(false);
        runtime.CompleteApply(false);

        Assert.Equal(DesktopFenceRuntimeState.CircuitOpen, runtime.State);
        Assert.True(runtime.TryBeginFailOpenRestore());
        Assert.False(runtime.TryBeginFailOpenRestore());
        Assert.False(runtime.TryBeginApply());

        now += TimeSpan.FromSeconds(11);
        Assert.True(runtime.TryBeginApply());
    }

    [Fact]
    public void ReconcileKeepsTheRuntimeOutOfReconnectUntilTheCurrentViewIsConfirmed()
    {
        var runtime = ReadyRuntime();

        runtime.MarkReconciling();

        Assert.Equal(DesktopFenceRuntimeState.Reconciling, runtime.State);
        Assert.False(runtime.TryBeginConnect());
        runtime.CompleteReconcile(true);
        Assert.True(runtime.IsReady);
    }

    [Fact]
    public void ObserveExplorer_WhenFingerprintChangesInReadyState_PreservesStableExplorer()
    {
        var runtime = ReadyRuntime();
        Assert.True(runtime.HasStableExplorer);

        runtime.ObserveExplorer(42, "refreshed-fingerprint");

        Assert.True(runtime.HasStableExplorer);
        Assert.True(runtime.IsReady);
    }

    private static DesktopFenceRuntimeCoordinator ReadyRuntime(Func<DateTimeOffset>? clock = null)
    {
        var runtime = new DesktopFenceRuntimeCoordinator(clock);
        runtime.ObserveExplorer(42, "items");
        runtime.ObserveExplorer(42, "items");
        Assert.True(runtime.TryBeginConnect());
        runtime.CompleteConnect(true);
        Assert.True(runtime.TryBeginApply());
        runtime.CompleteApply(true);
        return runtime;
    }
}
