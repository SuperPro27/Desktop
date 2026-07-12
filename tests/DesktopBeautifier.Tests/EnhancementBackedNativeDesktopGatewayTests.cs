using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class EnhancementBackedNativeDesktopGatewayTests
{
    [Fact]
    public void HideAndShow_AlwaysApplyCompleteIdentitySet()
    {
        var host = new FakeHost();
        var gateway = new EnhancementBackedNativeDesktopGateway(new FakeGateway(), host);

        Assert.True(gateway.TrySetItemsVisible([@"C:\Desktop\a.txt", @"C:\Desktop\b.txt"], visible: false));
        Assert.Equal(2, host.LastIdentities.Count);

        Assert.True(gateway.TrySetItemsVisible([@"C:\Desktop\a.txt"], visible: true));
        Assert.Equal([@"C:\Desktop\b.txt"], host.LastIdentities, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void EnhancementFailure_RollsBackHiddenSet()
    {
        var host = new FakeHost { FailNextApply = true };
        var gateway = new EnhancementBackedNativeDesktopGateway(new FakeGateway(), host);

        Assert.False(gateway.TrySetItemsVisible([@"C:\Desktop\a.txt"], visible: false));
        Assert.True(gateway.TrySetItemsVisible([@"C:\Desktop\b.txt"], visible: false));
        Assert.Equal([@"C:\Desktop\b.txt"], host.LastIdentities, StringComparer.OrdinalIgnoreCase);
    }

    private sealed class FakeHost : IDesktopFenceEnhancementHost
    {
        public bool IsActive { get; private set; } = true;
        public string? LastError { get; private set; }
        public bool FailNextApply { get; set; }
        public IReadOnlyList<string> LastIdentities { get; private set; } = [];

        public bool Start(string mode) => true;
        public bool Heartbeat() => true;
        public bool ApplyHiddenMembers(IReadOnlyCollection<string> identities)
        {
            if (FailNextApply)
            {
                FailNextApply = false;
                LastError = "failed";
                return false;
            }

            LastIdentities = identities.ToList();
            return true;
        }
        public NativeFenceApplyResult ApplyMemberLayout(NativeFenceLayoutState state) =>
            new(true, state.Generation, state.PlacementCount, state.PlacementCount, state.PlacementCount);
        public void RestoreAllIcons() => IsActive = false;
        public void Stop() => RestoreAllIcons();
        public void Dispose() => Stop();
    }

    private sealed class FakeGateway : INativeDesktopGateway
    {
        public string? LastError => null;
        public bool TryGetSnapshot(out NativeDesktopSnapshot snapshot)
        {
            snapshot = new NativeDesktopSnapshot([], new NativeDesktopPoint(0, 0), new NativeDesktopPoint(0, 0), false);
            return true;
        }
        public bool TryEnableManualPositioning() => true;
        public bool TryPositionItems(IReadOnlyDictionary<string, NativeDesktopPoint> positions) => true;
        public bool TrySetItemsVisible(IReadOnlyCollection<string> identities, bool visible) => false;
    }
}
