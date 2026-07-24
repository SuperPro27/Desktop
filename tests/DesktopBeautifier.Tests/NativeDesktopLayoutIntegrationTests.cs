using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeDesktopLayoutIntegrationTests
{
    [Fact]
    public void Capture_WhenExplorerDesktopIsAvailable_ReturnsValidMetricsAndUniqueIdentities()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var service = new NativeDesktopLayoutService();
        if (!service.TryGetAvailability(out _))
        {
            return;
        }

        var captured = service.TryCaptureLayout(out var snapshot);

        Assert.True(captured, snapshot?.Status);
        Assert.NotNull(snapshot);
        Assert.InRange(snapshot.IconPixels, 16, 256);
        Assert.InRange(snapshot.CellWidthPixels, 32, 512);
        Assert.InRange(snapshot.CellHeightPixels, 32, 512);
        Assert.Equal(
            snapshot.Items.Count,
            snapshot.Items
                .Select(item => ShellItemIdentityComparer.EffectiveName(item.Identity))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count());
        var desktopLayout = new MonitorLayoutService().GetCurrentLayout();
        if (snapshot.Items.Count > 0)
        {
            Assert.Contains(
                snapshot.Items,
                item =>
                    item.ScreenX >= desktopLayout.PhysicalVirtualBounds.X - snapshot.CellWidthPixels &&
                    item.ScreenX <= desktopLayout.PhysicalVirtualBounds.X +
                        desktopLayout.PhysicalVirtualBounds.Width &&
                    item.ScreenY >= desktopLayout.PhysicalVirtualBounds.Y - snapshot.CellHeightPixels &&
                    item.ScreenY <= desktopLayout.PhysicalVirtualBounds.Y +
                        desktopLayout.PhysicalVirtualBounds.Height);
        }

        var scannedItems = DesktopScanner.CreateDefault().Scan().ToList();
        if (scannedItems.Count > 0)
        {
            var capturedIdentities = snapshot.Items
                .Select(item => ShellItemIdentityComparer.EffectiveName(item.Identity))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.Contains(
                scannedItems,
                item => capturedIdentities.Contains(
                    ShellItemIdentityComparer.EffectiveName(item)));
        }
    }
}
