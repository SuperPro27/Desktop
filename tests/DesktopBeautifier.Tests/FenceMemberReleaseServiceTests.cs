using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMemberReleaseServiceTests
{
    [Fact]
    public void Release_ShowsAndPositionsBeforeRemovingMembership()
    {
        var config = CreateConfig(out var fence, out var item);
        var gateway = new FakeGateway();
        var target = new NativeDesktopPoint(640, 480);

        var released = new FenceMemberReleaseService().TryRelease(
            config, fence.Id, item.Id, target, gateway, out var error);

        Assert.True(released, error);
        Assert.Empty(fence.Items);
        Assert.Equal(["show", "position"], gateway.Operations);
        Assert.Equal(target, gateway.Positions[item.ShellIdentity!]);
    }

    [Fact]
    public void PositionFailure_RehidesAndPreservesMembership()
    {
        var config = CreateConfig(out var fence, out var item);
        var gateway = new FakeGateway { FailPosition = true };

        var released = new FenceMemberReleaseService().TryRelease(
            config, fence.Id, item.Id, new NativeDesktopPoint(640, 480), gateway, out _);

        Assert.False(released);
        Assert.Same(item, Assert.Single(fence.Items));
        Assert.Equal(["show", "position", "hide"], gateway.Operations);
    }

    [Fact]
    public void ShellProxyRelease_RestoresViewBeforeRemovingMembership()
    {
        var config = CreateConfig(out var fence, out var item);
        var host = new FakeMemberViewHost();
        var target = new NativeDesktopPoint(320, 240);

        var released = new FenceMemberReleaseService().TryRelease(
            config, fence.Id, item.Id, target, host, out var error);

        Assert.True(released, error);
        Assert.Empty(fence.Items);
        Assert.Equal(item.ShellIdentity, host.RestoredIdentity);
        Assert.Equal(target, host.RestoredPosition);
    }

    [Fact]
    public void ShellProxyRestoreFailure_PreservesMembership()
    {
        var config = CreateConfig(out var fence, out var item);
        var host = new FakeMemberViewHost { RestoreSucceeds = false };

        var released = new FenceMemberReleaseService().TryRelease(
            config, fence.Id, item.Id, new NativeDesktopPoint(10, 20), host, out _);

        Assert.False(released);
        Assert.Same(item, Assert.Single(fence.Items));
    }

    private static AppConfig CreateConfig(out FenceConfig fence, out FenceItemConfig item)
    {
        var config = AppConfig.CreateDefault();
        fence = config.Fences[0];
        item = new FenceItemConfig { ShellIdentity = @"C:\Desktop\one.txt" };
        fence.Items.Add(item);
        return config;
    }

    private sealed class FakeGateway : INativeDesktopGateway
    {
        public string? LastError => FailPosition ? "position failed" : null;
        public bool FailPosition { get; init; }
        public List<string> Operations { get; } = [];
        public IReadOnlyDictionary<string, NativeDesktopPoint> Positions { get; private set; } =
            new Dictionary<string, NativeDesktopPoint>();

        public bool TryGetSnapshot(out NativeDesktopSnapshot snapshot)
        {
            snapshot = new NativeDesktopSnapshot([], new NativeDesktopPoint(0, 0), new NativeDesktopPoint(0, 0), false);
            return true;
        }

        public bool TryEnableManualPositioning() => true;

        public bool TryPositionItems(IReadOnlyDictionary<string, NativeDesktopPoint> positions)
        {
            Operations.Add("position");
            Positions = positions;
            return !FailPosition;
        }

        public bool TrySetItemsVisible(IReadOnlyCollection<string> identities, bool visible)
        {
            Operations.Add(visible ? "show" : "hide");
            return true;
        }
    }

    private sealed class FakeMemberViewHost : IDesktopFenceMemberViewHost
    {
        public bool IsActive => true;
        public string? LastError => RestoreSucceeds ? null : "restore failed";
        public NativeMemberViewStatus MemberViewStatus => new(NativeMemberViewStatusKind.Ready, 1, 1, 1, 0, 1, 0, 60);
        public bool RestoreSucceeds { get; init; } = true;
        public string? RestoredIdentity { get; private set; }
        public NativeDesktopPoint? RestoredPosition { get; private set; }

        public bool Start(string mode) => true;
        public bool Heartbeat() => true;
        public DesktopFenceMemberViewApplyResult ApplyMembers(DesktopFenceMemberViewState state) =>
            new(true, state.Generation, state.NormalizedIdentities.Count, state.NormalizedIdentities.Count,
                state.NormalizedIdentities.Count, 1, 1, 1, 0, 60, []);
        public DesktopFenceMemberViewApplyResult Reconcile() =>
            new(true, 1, 0, 0, 0, 1, 1, 1, 0, 60, []);
        public bool RestoreMember(string identity, NativeDesktopPoint position)
        {
            RestoredIdentity = identity;
            RestoredPosition = position;
            return RestoreSucceeds;
        }
        public void RestoreAll() { }
        public void Stop() { }
        public void Dispose() { }
    }
}
