namespace DesktopBeautifier.Services;

public sealed class EnhancementBackedNativeDesktopGateway : INativeDesktopGateway
{
    private readonly INativeDesktopGateway _inner;
    private readonly IDesktopFenceEnhancementHost _enhancementHost;
    private readonly HashSet<string> _hiddenIdentities = new(StringComparer.OrdinalIgnoreCase);
    private string? _visibilityError;

    public EnhancementBackedNativeDesktopGateway(
        INativeDesktopGateway inner,
        IDesktopFenceEnhancementHost enhancementHost)
    {
        _inner = inner;
        _enhancementHost = enhancementHost;
    }

    public string? LastError => _visibilityError ?? _inner.LastError;

    public bool TryGetSnapshot(out NativeDesktopSnapshot snapshot)
    {
        _visibilityError = null;
        return _inner.TryGetSnapshot(out snapshot);
    }

    public bool TryEnableManualPositioning()
    {
        _visibilityError = null;
        return _inner.TryEnableManualPositioning();
    }

    public bool TryPositionItems(IReadOnlyDictionary<string, NativeDesktopPoint> positions)
    {
        _visibilityError = null;
        return _inner.TryPositionItems(positions);
    }

    public bool TrySetItemsVisible(IReadOnlyCollection<string> identities, bool visible)
    {
        var previous = _hiddenIdentities.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var normalized = identities
            .Select(NativeDesktopIdentity.Normalize)
            .Where(identity => identity.Length > 0)
            .ToList();
        if (visible)
        {
            _hiddenIdentities.ExceptWith(normalized);
        }
        else
        {
            _hiddenIdentities.UnionWith(normalized);
        }

        if (!_enhancementHost.IsActive ||
            !_enhancementHost.ApplyVisibleAreas(
            [
                new DesktopFenceVisibleArea(
                    "members",
                    0,
                    0,
                    0,
                    0,
                    _hiddenIdentities.ToList())
            ]))
        {
            _hiddenIdentities.Clear();
            _hiddenIdentities.UnionWith(previous);
            _visibilityError = _enhancementHost.LastError ?? "DesktopFenceTap 未能应用桌面成员显隐集合。";
            return false;
        }

        _visibilityError = null;
        return true;
    }
}
