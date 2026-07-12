using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeDesktopGatewayIntegrationTests
{
    [Fact]
    public void Snapshot_WhenExplicitlyEnabled_ReadsExplorerDesktopView()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable("DESKTOP_BEAUTIFIER_NATIVE_INTEGRATION"),
                "1",
                StringComparison.Ordinal))
        {
            return;
        }

        var gateway = new NativeDesktopGateway();

        var succeeded = gateway.TryGetSnapshot(out var snapshot);

        Assert.True(succeeded, gateway.LastError);
        Assert.True(snapshot.Spacing.X > 0);
        Assert.True(snapshot.Spacing.Y > 0);
        Assert.NotEmpty(snapshot.Items);
        Assert.All(snapshot.Items, item => Assert.False(string.IsNullOrWhiteSpace(item.ShellIdentity)));

        var first = snapshot.Items[0];
        var unchangedPosition = new Dictionary<string, NativeDesktopPoint>
        {
            [first.ShellIdentity] = first.Position
        };
        if (snapshot.AutoArrangeEnabled)
        {
            Assert.True(gateway.TryPositionItems(unchangedPosition), gateway.LastError);
            Assert.True(gateway.TryGetSnapshot(out snapshot), gateway.LastError);
            Assert.False(snapshot.AutoArrangeEnabled);
        }

        for (var index = 0; index < 100; index++)
        {
            Assert.True(gateway.TryPositionItems(unchangedPosition), gateway.LastError);
        }
    }
}
