using System.Runtime.InteropServices;
using System.Text.Json;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellFenceDropTargetIntegrationTests
{
    [Fact]
    public void ExplorerDesktopItem_DropCreatesMembershipWithoutChangingFilePath()
    {
        if (Environment.GetEnvironmentVariable("DESKTOP_BEAUTIFIER_SHELL_DROP_INTEGRATION") != "1")
        {
            return;
        }

        var appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopBeautifier");
        var configPath = Path.Combine(appData, "config.json");
        var logPath = Path.Combine(appData, "startup-current.log");
        var configBefore = File.ReadAllText(configPath);
        var config = JsonSerializer.Deserialize<AppConfig>(
            configBefore,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var fence = Assert.Single(config.Fences.Take(1));
        var gateway = new NativeDesktopGateway();
        Assert.True(gateway.TryGetSnapshot(out var snapshot), gateway.LastError);
        var existingMembers = config.Fences
            .SelectMany(candidate => candidate.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var item = snapshot.Items
            .Where(candidate =>
                Path.IsPathFullyQualified(candidate.ShellIdentity) &&
                !existingMembers.Contains(NativeDesktopIdentity.Normalize(candidate.ShellIdentity)))
            .MaxBy(candidate => (long)candidate.Position.X * candidate.Position.X +
                (long)candidate.Position.Y * candidate.Position.Y)!;
        Assert.NotNull(item);
        var originalPosition = item.Position;
        var originalPath = item.ShellIdentity;
        Assert.True(File.Exists(originalPath) || Directory.Exists(originalPath));

        var layout = new MonitorLayoutService().GetCurrentLayout();
        var bounds = MonitorLayoutService.ToCanvasBounds(fence, layout);
        var target = DesktopCoordinateMapper.CanvasToScreenPixels(
            bounds.X + bounds.Width / 2,
            bounds.Y + Math.Max(48, bounds.Height / 2),
            layout);
        var logLength = File.Exists(logPath) ? new FileInfo(logPath).Length : 0;

        try
        {
            RaiseDrag(
                snapshot.ViewOriginScreen.X + item.Position.X + snapshot.Spacing.X / 2,
                snapshot.ViewOriginScreen.Y + item.Position.Y + Math.Min(snapshot.Spacing.X, snapshot.Spacing.Y) / 2,
                (int)Math.Round(target.X),
                (int)Math.Round(target.Y));
            Thread.Sleep(2200);

            var newLog = ReadLogTail(logPath, logLength);
            Assert.Contains("Shell fence drop committed:", newLog, StringComparison.Ordinal);
            var configAfter = JsonSerializer.Deserialize<AppConfig>(
                File.ReadAllText(configPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            Assert.Contains(
                configAfter.Fences.Single(candidate => candidate.Id == fence.Id).Items,
                member => string.Equals(
                    NativeDesktopFenceLayoutService.ResolveIdentity(member),
                    NativeDesktopIdentity.Normalize(item.ShellIdentity),
                    StringComparison.OrdinalIgnoreCase));
            Assert.True(File.Exists(originalPath) || Directory.Exists(originalPath));
            Assert.True(gateway.TryGetSnapshot(out var afterSnapshot), gateway.LastError);
            var afterItem = Assert.Single(afterSnapshot.Items.Where(candidate => string.Equals(
                NativeDesktopIdentity.Normalize(candidate.ShellIdentity),
                NativeDesktopIdentity.Normalize(item.ShellIdentity),
                StringComparison.OrdinalIgnoreCase)));
            Assert.NotEqual(originalPosition, afterItem.Position);
        }
        finally
        {
            File.WriteAllText(configPath, configBefore);
            gateway.TryPositionItems(new Dictionary<string, NativeDesktopPoint>
            {
                [item.ShellIdentity] = originalPosition
            });
        }
    }

    private static string ReadLogTail(string path, long offset)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        stream.Position = Math.Min(offset, stream.Length);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void RaiseDrag(int startX, int startY, int endX, int endY)
    {
        var previousDpiContext = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            SetCursorPos(startX, startY);
            Thread.Sleep(150);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(180);
            for (var step = 1; step <= 24; step++)
            {
                SetCursorPos(
                    startX + (endX - startX) * step / 24,
                    startY + (endY - startY) * step / 24);
                Thread.Sleep(25);
            }

            Thread.Sleep(180);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        }
        finally
        {
            if (previousDpiContext != IntPtr.Zero)
            {
                SetThreadDpiAwarenessContext(previousDpiContext);
            }
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);
}
