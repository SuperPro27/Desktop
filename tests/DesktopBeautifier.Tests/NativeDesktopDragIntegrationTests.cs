using System.Runtime.InteropServices;
using System.Text.Json;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeDesktopDragIntegrationTests
{
    [Fact]
    public void VisibleFence_DragInCreatesMembership_DragOutRemovesMembership()
    {
        if (Environment.GetEnvironmentVariable("DESKTOP_BEAUTIFIER_DRAG_INTEGRATION") != "1")
        {
            return;
        }

        var configPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopBeautifier",
            "config.json");
        var config = LoadConfig(configPath);
        var targetFence = Assert.Single(config.Fences.Take(1));
        var gateway = new NativeDesktopGateway();
        Assert.True(gateway.TryGetSnapshot(out var snapshot), gateway.LastError);
        var existingIdentities = config.Fences.SelectMany(fence => fence.Items)
            .Select(NativeDesktopFenceLayoutService.ResolveIdentity)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates = snapshot.Items.Where(item =>
            Path.IsPathFullyQualified(item.ShellIdentity) &&
            !existingIdentities.Contains(NativeDesktopIdentity.Normalize(item.ShellIdentity))).ToList();
        Assert.NotEmpty(candidates);

        foreach (var fence in config.Fences)
        {
            fence.Items.Clear();
        }
        targetFence.Items.Add(CreateMember(candidates[0]));
        var layoutEngine = new FenceMemberLayoutEngine();
        var monitorLayout = new MonitorLayoutService().GetCurrentLayout();
        var provisionalLayout = layoutEngine.CreateLayout(config, snapshot, monitorLayout);
        var provisionalTarget = Assert.Single(provisionalLayout.Positions).Value;
        var nativeItem = candidates.MaxBy(item =>
        {
            var dx = item.Position.X - provisionalTarget.X;
            var dy = item.Position.Y - provisionalTarget.Y;
            return (long)dx * dx + (long)dy * dy;
        })!;
        targetFence.Items.Clear();
        targetFence.Items.Add(CreateMember(nativeItem));
        var originalPosition = nativeItem.Position;
        var originalIdentity = nativeItem.ShellIdentity;
        var layout = layoutEngine.CreateLayout(config, snapshot, monitorLayout);
        Assert.True(layout.Positions.TryGetValue(nativeItem.ShellIdentity, out var targetPosition));

        try
        {
            RaiseDrag(snapshot, originalPosition, targetPosition);
            Thread.Sleep(2200);

            Assert.True(gateway.TryGetSnapshot(out var movedSnapshot), gateway.LastError);
            var movedItem = FindItem(movedSnapshot, originalIdentity);
            Assert.True(
                movedItem.Position != originalPosition,
                $"Explorer 图标未移动。origin={snapshot.ViewOriginScreen}, start={originalPosition}, " +
                $"target={targetPosition}, spacing={snapshot.Spacing}");
            Assert.True(HasMembership(configPath, originalIdentity), "拖入后没有建立分区成员关系。");

            var outsidePosition = FindOutsideFencePosition(config, movedSnapshot);
            RaiseDrag(movedSnapshot, movedItem.Position, outsidePosition);
            Thread.Sleep(2200);

            Assert.False(HasMembership(configPath, originalIdentity), "拖出后没有解除分区成员关系。");
            Assert.Equal(originalIdentity, FindItem(GetSnapshot(gateway), originalIdentity).ShellIdentity);
        }
        finally
        {
            gateway.TryPositionItems(new Dictionary<string, NativeDesktopPoint>
            {
                [originalIdentity] = originalPosition
            });
        }
    }

    private static NativeDesktopSnapshot GetSnapshot(NativeDesktopGateway gateway)
    {
        Assert.True(gateway.TryGetSnapshot(out var snapshot), gateway.LastError);
        return snapshot;
    }

    private static FenceItemConfig CreateMember(NativeDesktopItem item) => new()
    {
        ShellIdentity = item.ShellIdentity,
        DisplayName = item.DisplayName,
        Kind = "shell"
    };

    private static NativeDesktopItem FindItem(NativeDesktopSnapshot snapshot, string identity) =>
        Assert.Single(snapshot.Items.Where(item => string.Equals(
            NativeDesktopIdentity.Normalize(item.ShellIdentity),
            NativeDesktopIdentity.Normalize(identity),
            StringComparison.OrdinalIgnoreCase)));

    private static bool HasMembership(string configPath, string identity) =>
        LoadConfig(configPath).Fences.SelectMany(fence => fence.Items).Any(item => string.Equals(
            NativeDesktopFenceLayoutService.ResolveIdentity(item),
            NativeDesktopIdentity.Normalize(identity),
            StringComparison.OrdinalIgnoreCase));

    private static AppConfig LoadConfig(string path) =>
        JsonSerializer.Deserialize<AppConfig>(
            File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ??
        throw new InvalidOperationException("无法读取测试配置。");

    private static NativeDesktopPoint FindOutsideFencePosition(
        AppConfig config,
        NativeDesktopSnapshot snapshot)
    {
        var layout = new MonitorLayoutService().GetCurrentLayout();
        var spacingX = Math.Max(48, snapshot.Spacing.X);
        var spacingY = Math.Max(48, snapshot.Spacing.Y);
        for (var y = 0; y < layout.PhysicalVirtualBounds.Height; y += spacingY)
        {
            for (var x = 0; x < layout.PhysicalVirtualBounds.Width; x += spacingX)
            {
                var screenX = snapshot.ViewOriginScreen.X + x + spacingX / 2;
                var screenY = snapshot.ViewOriginScreen.Y + y + Math.Min(spacingX, spacingY) / 2;
                var canvas = DesktopCoordinateMapper.ScreenPixelsToCanvas(screenX, screenY, layout);
                if (config.Fences.All(fence =>
                {
                    var bounds = MonitorLayoutService.ToCanvasBounds(fence, layout);
                    return canvas.X < bounds.X || canvas.X > bounds.X + bounds.Width ||
                           canvas.Y < bounds.Y || canvas.Y > bounds.Y + bounds.Height;
                }))
                {
                    return new NativeDesktopPoint(x, y);
                }
            }
        }

        throw new InvalidOperationException("没有找到可用于拖出测试的安全桌面位置。");
    }

    private static void RaiseDrag(
        NativeDesktopSnapshot snapshot,
        NativeDesktopPoint start,
        NativeDesktopPoint end)
    {
        var startX = snapshot.ViewOriginScreen.X + start.X + snapshot.Spacing.X / 2;
        var iconCenterOffsetY = Math.Min(snapshot.Spacing.X, snapshot.Spacing.Y) / 2;
        var startY = snapshot.ViewOriginScreen.Y + start.Y + iconCenterOffsetY;
        var endX = snapshot.ViewOriginScreen.X + end.X + snapshot.Spacing.X / 2;
        var endY = snapshot.ViewOriginScreen.Y + end.Y + iconCenterOffsetY;
        var previousDpiContext = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            MoveCursor(startX, startY);
            Thread.Sleep(150);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(150);
            for (var step = 1; step <= 20; step++)
            {
                MoveCursor(
                    startX + (endX - startX) * step / 20,
                    startY + (endY - startY) * step / 20);
                Thread.Sleep(20);
            }
            Thread.Sleep(150);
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

    private static void MoveCursor(int x, int y)
    {
        Assert.True(SetCursorPos(x, y), $"无法移动测试鼠标到 ({x}, {y})。");
        Assert.True(GetCursorPos(out var actual), "无法读取测试鼠标位置。");
        Assert.InRange(actual.X, x - 2, x + 2);
        Assert.InRange(actual.Y, y - 2, y + 2);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);
}
