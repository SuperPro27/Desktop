using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceSnapServiceTests
{
    [Fact]
    public void Adjust_ClampsFenceInsideDesktop()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(-40, 760, 360, 160),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(0, bounds.X);
        Assert.Equal(740, bounds.Y);
        Assert.Equal(360, bounds.Width);
        Assert.Equal(160, bounds.Height);
    }

    [Fact]
    public void Adjust_SnapsNearDesktopEdgesWithinTwelvePixels()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(9, 11, 360, 240),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(0, bounds.X);
        Assert.Equal(0, bounds.Y);
    }

    [Fact]
    public void AdjustWithGuides_ReturnsDesktopEdgeGuidesWhenSnapped()
    {
        var result = FenceSnapService.AdjustWithGuides(
            new FenceBounds(9, 11, 360, 240),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(0, result.Bounds.X);
        Assert.Equal(0, result.Bounds.Y);
        Assert.Contains(result.Guides, guide =>
            guide.Orientation == SnapGuideOrientation.Vertical &&
            guide.Position == 0 &&
            guide.Length == 900 &&
            guide.Kind == SnapGuideKind.DesktopEdge);
        Assert.Contains(result.Guides, guide =>
            guide.Orientation == SnapGuideOrientation.Horizontal &&
            guide.Position == 0 &&
            guide.Length == 1200 &&
            guide.Kind == SnapGuideKind.DesktopEdge);
    }

    [Fact]
    public void SnapGuide_ExposesLineCoordinatesForRendering()
    {
        var vertical = new SnapGuide(SnapGuideOrientation.Vertical, 42, SnapGuideKind.FenceEdge, 900);
        var horizontal = new SnapGuide(SnapGuideOrientation.Horizontal, 96, SnapGuideKind.FenceEdge, 1200);

        Assert.Equal(42, vertical.X1);
        Assert.Equal(0, vertical.Y1);
        Assert.Equal(42, vertical.X2);
        Assert.Equal(900, vertical.Y2);
        Assert.Equal(0, horizontal.X1);
        Assert.Equal(96, horizontal.Y1);
        Assert.Equal(1200, horizontal.X2);
        Assert.Equal(96, horizontal.Y2);
    }

    [Fact]
    public void Adjust_SnapsRightAndBottomNearDesktopEdges()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(832, 652, 360, 240),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(840, bounds.X);
        Assert.Equal(660, bounds.Y);
    }

    [Fact]
    public void Adjust_SnapsToSiblingFenceEdgesWithinTenPixels()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(489, 197, 260, 160),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences:
            [
                new FenceBounds(120, 200, 360, 240)
            ]);

        Assert.Equal(480, bounds.X);
        Assert.Equal(200, bounds.Y);
    }

    [Fact]
    public void AdjustWithGuides_ReturnsSiblingEdgeGuidesWhenAligned()
    {
        var result = FenceSnapService.AdjustWithGuides(
            new FenceBounds(489, 197, 260, 160),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences:
            [
                new FenceBounds(120, 200, 360, 240)
            ]);

        Assert.Equal(480, result.Bounds.X);
        Assert.Equal(200, result.Bounds.Y);
        Assert.Contains(result.Guides, guide =>
            guide.Orientation == SnapGuideOrientation.Vertical &&
            guide.Position == 480 &&
            guide.Kind == SnapGuideKind.FenceEdge);
        Assert.Contains(result.Guides, guide =>
            guide.Orientation == SnapGuideOrientation.Horizontal &&
            guide.Position == 200 &&
            guide.Kind == SnapGuideKind.FenceEdge);
    }

    [Fact]
    public void Adjust_SelectsNearestSiblingIndependentOfEnumerationOrder()
    {
        var requested = new FenceBounds(492, 100, 200, 160);
        var near = new FenceBounds(500, 100, 200, 160);
        var far = new FenceBounds(482, 100, 200, 160);

        var first = FenceSnapService.Adjust(requested, 1200, 900, [far, near]);
        var second = FenceSnapService.Adjust(requested, 1200, 900, [near, far]);

        Assert.Equal(500, first.X);
        Assert.Equal(first, second);
    }

    [Fact]
    public void AdjustWithGuides_MoveModeKeepsSnapUntilReleaseThresholdIsCrossed()
    {
        var state = new FenceSnapState();
        var sibling = new FenceBounds(500, 100, 200, 160);

        var snapped = FenceSnapService.AdjustWithGuides(
            new FenceBounds(494, 100, 200, 160),
            1200,
            900,
            [sibling],
            state: state);
        var held = FenceSnapService.AdjustWithGuides(
            new FenceBounds(512, 100, 200, 160),
            1200,
            900,
            [sibling],
            state: state);
        var released = FenceSnapService.AdjustWithGuides(
            new FenceBounds(522, 100, 200, 160),
            1200,
            900,
            [sibling],
            state: state);

        Assert.Equal(500, snapped.Bounds.X);
        Assert.Equal(500, held.Bounds.X);
        Assert.Equal(522, released.Bounds.X);
    }

    [Fact]
    public void AdjustWithGuides_ResizeModeSnapsRightAndBottomEdgesToDesktop()
    {
        var result = FenceSnapService.AdjustWithGuides(
            new FenceBounds(100, 100, 1092, 792),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: [],
            mode: FenceSnapMode.Resize);

        Assert.Equal(100, result.Bounds.X);
        Assert.Equal(100, result.Bounds.Y);
        Assert.Equal(1100, result.Bounds.Width);
        Assert.Equal(800, result.Bounds.Height);
        Assert.Contains(result.Guides, guide =>
            guide.Orientation == SnapGuideOrientation.Vertical &&
            guide.Position == 1200 &&
            guide.Kind == SnapGuideKind.DesktopEdge);
        Assert.Contains(result.Guides, guide =>
            guide.Orientation == SnapGuideOrientation.Horizontal &&
            guide.Position == 900 &&
            guide.Kind == SnapGuideKind.DesktopEdge);
    }

    [Fact]
    public void AdjustWithGuides_ResizeModeSnapsRightAndBottomEdgesToSibling()
    {
        var result = FenceSnapService.AdjustWithGuides(
            new FenceBounds(120, 100, 371, 209),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences:
            [
                new FenceBounds(500, 300, 240, 180)
            ],
            mode: FenceSnapMode.Resize);

        Assert.Equal(120, result.Bounds.X);
        Assert.Equal(100, result.Bounds.Y);
        Assert.Equal(380, result.Bounds.Width);
        Assert.Equal(200, result.Bounds.Height);
        Assert.Contains(result.Guides, guide =>
            guide.Orientation == SnapGuideOrientation.Vertical &&
            guide.Position == 500 &&
            guide.Kind == SnapGuideKind.FenceEdge);
        Assert.Contains(result.Guides, guide =>
            guide.Orientation == SnapGuideOrientation.Horizontal &&
            guide.Position == 300 &&
            guide.Kind == SnapGuideKind.FenceEdge);
    }

    [Fact]
    public void AdjustWithGuides_ResizeModeSelectsNearestEdgeIndependentOfEnumerationOrder()
    {
        var requested = new FenceBounds(100, 100, 396, 240);
        var near = new FenceBounds(500, 500, 200, 160);
        var far = new FenceBounds(490, 500, 200, 160);

        var first = FenceSnapService.AdjustWithGuides(
            requested,
            1200,
            900,
            [far, near],
            mode: FenceSnapMode.Resize);
        var second = FenceSnapService.AdjustWithGuides(
            requested,
            1200,
            900,
            [near, far],
            mode: FenceSnapMode.Resize);

        Assert.Equal(400, first.Bounds.Width);
        Assert.Equal(first.Bounds, second.Bounds);
    }

    [Fact]
    public void AdjustWithGuides_ResizeModeKeepsSnapUntilReleaseThresholdIsCrossed()
    {
        var state = new FenceSnapState();
        var sibling = new FenceBounds(500, 500, 200, 160);

        var snapped = FenceSnapService.AdjustWithGuides(
            new FenceBounds(100, 100, 394, 240),
            1200,
            900,
            [sibling],
            mode: FenceSnapMode.Resize,
            state: state);
        var held = FenceSnapService.AdjustWithGuides(
            new FenceBounds(100, 100, 412, 240),
            1200,
            900,
            [sibling],
            mode: FenceSnapMode.Resize,
            state: state);
        var released = FenceSnapService.AdjustWithGuides(
            new FenceBounds(100, 100, 422, 240),
            1200,
            900,
            [sibling],
            mode: FenceSnapMode.Resize,
            state: state);

        Assert.Equal(400, snapped.Bounds.Width);
        Assert.Equal(400, held.Bounds.Width);
        Assert.Equal(422, released.Bounds.Width);
    }

    [Fact]
    public void AdjustWithGuides_ResizeModeDoesNotLockMinimumSize()
    {
        var state = new FenceSnapState();

        var minimum = FenceSnapService.AdjustWithGuides(
            new FenceBounds(100, 100, 180, 100),
            1200,
            900,
            [],
            mode: FenceSnapMode.Resize,
            state: state);
        var expanded = FenceSnapService.AdjustWithGuides(
            new FenceBounds(100, 100, 230, 130),
            1200,
            900,
            [],
            mode: FenceSnapMode.Resize,
            state: state);

        Assert.Equal(220, minimum.Bounds.Width);
        Assert.Equal(120, minimum.Bounds.Height);
        Assert.Equal(230, expanded.Bounds.Width);
        Assert.Equal(130, expanded.Bounds.Height);
    }

    [Fact]
    public void Adjust_ClampsResizeToMinimumAndDesktopBounds()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(1040, 820, 80, 40),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(980, bounds.X);
        Assert.Equal(780, bounds.Y);
        Assert.Equal(220, bounds.Width);
        Assert.Equal(120, bounds.Height);
    }
}
