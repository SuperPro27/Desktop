namespace DesktopBeautifier.Services;

public enum DesktopContextMenuKind
{
    None,
    Desktop,
    Fence,
    Cover,
    FastItem
}

public sealed class ContextMenuCoordinator
{
    public DesktopContextMenuKind ActiveKind { get; private set; }

    public DesktopContextMenuKind Show(DesktopContextMenuKind kind)
    {
        var previous = ActiveKind;
        ActiveKind = kind;
        return previous;
    }

    public bool Close(DesktopContextMenuKind kind)
    {
        if (ActiveKind != kind)
        {
            return false;
        }

        ActiveKind = DesktopContextMenuKind.None;
        return true;
    }

    public void CloseAll()
    {
        ActiveKind = DesktopContextMenuKind.None;
    }
}
