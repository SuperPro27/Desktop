using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceDragVisualStateTests
{
    [Fact]
    public void Clear_RemovesHighlightAndInsertionTarget()
    {
        var state = new FenceDragVisualState
        {
            IsDropTargetHighlighted = true,
            IsSnapHighlighted = true,
            InsertionBeforeItemId = "item-b"
        };

        state.Clear();

        Assert.False(state.IsDropTargetHighlighted);
        Assert.False(state.IsSnapHighlighted);
        Assert.Null(state.InsertionBeforeItemId);
    }

    [Fact]
    public void Properties_NotifyWhenChanged()
    {
        var changed = new List<string?>();
        var state = new FenceDragVisualState();
        state.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        state.IsDropTargetHighlighted = true;
        state.IsSnapHighlighted = true;
        state.InsertionBeforeItemId = "item-a";

        Assert.Contains(nameof(FenceDragVisualState.IsDropTargetHighlighted), changed);
        Assert.Contains(nameof(FenceDragVisualState.IsSnapHighlighted), changed);
        Assert.Contains(nameof(FenceDragVisualState.InsertionBeforeItemId), changed);
    }
}
