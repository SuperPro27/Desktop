using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private const double DesktopItemDefaultLeft = 28;
    private const double DesktopItemDefaultTop = 28;
    private const double DesktopItemWidth = 86;
    private const double DesktopItemHeight = 100;
    private const double DesktopItemColumnStep = 94;
    private const double DesktopItemRowStep = 112;
    private const double DesktopItemBottomInset = 24;
    private readonly AppConfig _config;
    private DesktopLayout? _desktopLayout;
    private double _looseDesktopIconPixels = 48;
    private double _looseDesktopItemWidth = 86;
    private double _looseDesktopItemHeight = 100;

    public event Action? SelectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel(AppConfig config, IEnumerable<FenceItemConfig>? desktopItems = null)
    {
        _config = config;
        Fences = new ObservableCollection<FenceViewModel>(config.Fences.Select(fence => new FenceViewModel(fence)));
        DesktopItems = new ObservableCollection<FenceItemConfig>(desktopItems ?? []);
        foreach (var item in DesktopItems)
        {
            ShellItemIdentityComparer.Ensure(item);
        }

        RefreshNativeDesktopVisualMetricsCore(rootDpiScale: 1);
    }

    public ObservableCollection<FenceItemConfig> DesktopItems { get; }

    public ObservableCollection<FenceViewModel> Fences { get; }

    public double LooseDesktopIconPixels
    {
        get => _looseDesktopIconPixels;
        private set => SetVisualMetric(ref _looseDesktopIconPixels, value);
    }

    public double LooseDesktopItemWidth
    {
        get => _looseDesktopItemWidth;
        private set => SetVisualMetric(ref _looseDesktopItemWidth, value);
    }

    public double LooseDesktopItemHeight
    {
        get => _looseDesktopItemHeight;
        private set => SetVisualMetric(ref _looseDesktopItemHeight, value);
    }

    public bool AutoArrangeLooseDesktopIcons =>
        _config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons;

    public ObservableCollection<SnapGuide> ActiveSnapGuides { get; } = [];

    public bool SetAutoArrangeLooseDesktopIcons(bool enabled)
    {
        if (_config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons == enabled)
        {
            return false;
        }

        _config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons = enabled;
        OnPropertyChanged(nameof(AutoArrangeLooseDesktopIcons));
        if (enabled)
        {
            ArrangeLooseDesktopItems();
        }

        return true;
    }

    public bool ArrangeLooseDesktopItems(bool markLayoutRevision = true)
    {
        if (_desktopLayout is null)
        {
            return false;
        }

        var changed = false;
        var primary = _desktopLayout.FindPrimaryWorkArea();
        var groups = new Dictionary<string, List<FenceItemConfig>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in DesktopItems)
        {
            var layout = FindDesktopItemLayout(item);
            if (layout is null)
            {
                layout = new DesktopItemLayoutConfig
                {
                    Path = item.Path,
                    ShellIdentity = item.ShellIdentity.Clone()
                };
                _config.DesktopItemLayouts.Add(layout);
            }

            var monitor = _desktopLayout.FindWorkArea(layout.MonitorId) ?? primary;
            layout.MonitorId = monitor.MonitorId;
            if (!groups.TryGetValue(monitor.MonitorId, out var group))
            {
                group = [];
                groups[monitor.MonitorId] = group;
            }

            group.Add(item);
        }

        foreach (var monitor in GetDefaultDesktopItemMonitorOrder())
        {
            if (!groups.TryGetValue(monitor.MonitorId, out var group))
            {
                continue;
            }

            for (var index = 0; index < group.Count; index++)
            {
                var item = group[index];
                var layout = FindDesktopItemLayout(item)!;
                var placement = CreateDesktopItemPlacement(monitor, index);
                var width = GetDesktopItemWidth(monitor);
                var height = GetDesktopItemHeight(monitor);
                changed |=
                    !string.Equals(layout.MonitorId, placement.MonitorId, StringComparison.OrdinalIgnoreCase) ||
                    Math.Abs(layout.X - placement.X) >= 0.1 ||
                    Math.Abs(layout.Y - placement.Y) >= 0.1 ||
                    Math.Abs(layout.Width - width) >= 0.1 ||
                    Math.Abs(layout.Height - height) >= 0.1;
                layout.Path = item.Path;
                layout.ShellIdentity = item.ShellIdentity.Clone();
                layout.MonitorId = placement.MonitorId;
                layout.X = placement.X;
                layout.Y = placement.Y;
                layout.Width = width;
                layout.Height = height;
                layout.PositionResolved = true;
                ApplyDesktopItemLayout(item, DesktopItems.IndexOf(item));
            }
        }

        if (changed && markLayoutRevision)
        {
            MarkVirtualDesktopLayoutChanged();
        }

        return changed;
    }

    public void UpdateNativeDesktopMetrics(
        NativeDesktopLayoutSnapshot snapshot,
        DesktopLayout desktopLayout)
    {
        var settings = _config.NativeDesktopLayout;
        if (snapshot.IconPixels is >= 16 and <= 256)
        {
            settings.IconPixels = snapshot.IconPixels;
        }

        if (snapshot.CellWidthPixels is >= 32 and <= 512)
        {
            settings.CellWidthPixels = snapshot.CellWidthPixels;
        }

        if (snapshot.CellHeightPixels is >= 32 and <= 512)
        {
            settings.CellHeightPixels = snapshot.CellHeightPixels;
        }

        _desktopLayout = desktopLayout;
        RefreshNativeDesktopVisualMetricsCore(desktopLayout.RootDpiScale);
    }

    public void RefreshNativeDesktopVisualMetrics(DesktopLayout desktopLayout)
    {
        _desktopLayout = desktopLayout;
        RefreshNativeDesktopVisualMetricsCore(desktopLayout.RootDpiScale);
    }

    public int ImportNativeDesktopLayout(
        NativeDesktopLayoutSnapshot snapshot,
        DesktopLayout desktopLayout,
        bool onlyUnresolved)
    {
        _desktopLayout = desktopLayout;
        UpdateNativeDesktopMetrics(snapshot, desktopLayout);
        var placements = snapshot.Items
            .GroupBy(
                placement => ShellItemIdentityComparer.EffectiveName(placement.Identity),
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First(),
                StringComparer.OrdinalIgnoreCase);
        var imported = 0;
        for (var index = 0; index < DesktopItems.Count; index++)
        {
            var item = DesktopItems[index];
            var layout = FindDesktopItemLayout(item);
            if (onlyUnresolved && layout?.PositionResolved == true)
            {
                continue;
            }

            if (!placements.TryGetValue(
                    ShellItemIdentityComparer.EffectiveName(item),
                    out var placement) ||
                !NativeDesktopLayoutMapper.TryMapToDesktopLayout(
                    placement,
                    snapshot,
                    desktopLayout,
                    out var mapped))
            {
                continue;
            }

            if (layout is null)
            {
                layout = new DesktopItemLayoutConfig();
                _config.DesktopItemLayouts.Add(layout);
            }

            layout.Path = item.Path;
            layout.ShellIdentity = item.ShellIdentity.Clone();
            layout.MonitorId = mapped.MonitorId;
            layout.X = mapped.X;
            layout.Y = mapped.Y;
            layout.Width = mapped.Width;
            layout.Height = mapped.Height;
            layout.PositionResolved = true;
            ApplyDesktopItemLayout(item, index);
            imported++;
        }

        return imported;
    }

    public IReadOnlyList<NativeDesktopWritePosition> CreateNativeDesktopWritePositions(
        DesktopLayout desktopLayout)
    {
        var positions = new List<NativeDesktopWritePosition>(DesktopItems.Count);
        var occupied = new List<(string MonitorId, double X, double Y)>();
        var cellWidth = _config.NativeDesktopLayout.CellWidthPixels is >= 32 and <= 512
            ? _config.NativeDesktopLayout.CellWidthPixels
            : DesktopItemColumnStep;
        var cellHeight = _config.NativeDesktopLayout.CellHeightPixels is >= 32 and <= 512
            ? _config.NativeDesktopLayout.CellHeightPixels
            : DesktopItemRowStep;
        foreach (var item in DesktopItems)
        {
            var itemLayout = FindDesktopItemLayout(item);
            if (itemLayout is null)
            {
                continue;
            }

            var monitor = desktopLayout.FindWorkArea(itemLayout.MonitorId) ??
                desktopLayout.FindPrimaryWorkArea();
            var mapped = NativeDesktopLayoutMapper.MapToNativePosition(itemLayout, desktopLayout);
            var x = Math.Clamp(
                mapped.ScreenX,
                monitor.X,
                Math.Max(monitor.X, monitor.Right - cellWidth));
            var y = Math.Clamp(
                mapped.ScreenY,
                monitor.Y,
                Math.Max(monitor.Y, monitor.Bottom - cellHeight));
            (x, y) = FindAvailableNativePosition(
                monitor,
                x,
                y,
                cellWidth,
                cellHeight,
                occupied);
            occupied.Add((monitor.MonitorId, x, y));
            positions.Add(new NativeDesktopWritePosition(
                item.ShellIdentity.Clone(),
                x,
                y));
        }

        return positions;
    }

    private static (double X, double Y) FindAvailableNativePosition(
        MonitorWorkArea monitor,
        double preferredX,
        double preferredY,
        double cellWidth,
        double cellHeight,
        IReadOnlyList<(string MonitorId, double X, double Y)> occupied)
    {
        bool IsAvailable(double x, double y)
        {
            return !occupied.Any(existing =>
                string.Equals(
                    existing.MonitorId,
                    monitor.MonitorId,
                    StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(existing.X - x) < cellWidth &&
                Math.Abs(existing.Y - y) < cellHeight);
        }

        if (IsAvailable(preferredX, preferredY))
        {
            return (preferredX, preferredY);
        }

        var columns = Math.Max(1, (int)Math.Floor(monitor.Width / cellWidth));
        var rows = Math.Max(1, (int)Math.Floor(monitor.Height / cellHeight));
        var preferredColumn = Math.Clamp(
            (int)Math.Round((preferredX - monitor.X) / cellWidth),
            0,
            columns - 1);
        var preferredRow = Math.Clamp(
            (int)Math.Round((preferredY - monitor.Y) / cellHeight),
            0,
            rows - 1);
        var start = preferredRow * columns + preferredColumn;
        for (var offset = 1; offset < columns * rows; offset++)
        {
            var index = (start + offset) % (columns * rows);
            var x = monitor.X + index % columns * cellWidth;
            var y = monitor.Y + index / columns * cellHeight;
            if (IsAvailable(x, y))
            {
                return (x, y);
            }
        }

        return (preferredX, preferredY);
    }

    public void MarkDesktopPositionsResolved()
    {
        foreach (var item in DesktopItems)
        {
            var layout = FindDesktopItemLayout(item);
            if (layout is not null)
            {
                layout.PositionResolved = true;
            }
        }
    }

    public void MarkVirtualDesktopLayoutChanged()
    {
        _config.NativeDesktopLayout.VirtualLayoutRevision++;
    }

    public FenceViewModel AddFence(string? monitorId = null)
    {
        var config = new FenceConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = "新分区",
            X = 120 + Fences.Count * 24,
            Y = 120 + Fences.Count * 24,
            IconSize = _config.Theme.DefaultIconSize,
            ShowLabels = _config.Theme.DefaultShowLabels
        };

        config.MonitorId =
            _desktopLayout?.FindWorkArea(monitorId ?? string.Empty)?.MonitorId ??
            _desktopLayout?.PrimaryMonitorId ??
            "primary";
        _config.Fences.Add(config);
        var fence = new FenceViewModel(config);
        fence.SetNativeDesktopMetrics(
            LooseDesktopIconPixels,
            LooseDesktopItemWidth,
            LooseDesktopItemHeight);
        if (_desktopLayout is not null)
        {
            fence.SetCanvasBounds(MonitorLayoutService.ToCanvasBounds(config, _desktopLayout));
        }

        Fences.Add(fence);
        return fence;
    }

    public void RemoveFence(FenceViewModel fence)
    {
        var config = _config.Fences.FirstOrDefault(item => item.Id == fence.Id);
        if (config is not null)
        {
            _config.Fences.Remove(config);
        }

        Fences.Remove(fence);
    }

    public void SelectItem(FenceItemConfig item)
    {
        ClearSelection();
        item.IsSelected = true;
        SelectionChanged?.Invoke();
    }

    public void ClearSelection()
    {
        foreach (var item in AllItems())
        {
            item.IsSelected = false;
        }
        SelectionChanged?.Invoke();
    }

    public SelectedDesktopItemContext? GetSelectedItem()
    {
        var desktopItem = DesktopItems.FirstOrDefault(item => item.IsSelected);
        if (desktopItem is not null)
        {
            return new SelectedDesktopItemContext(desktopItem, null);
        }

        foreach (var fence in Fences)
        {
            var fenceItem = fence.Items.FirstOrDefault(item => item.IsSelected);
            if (fenceItem is not null)
            {
                return new SelectedDesktopItemContext(fenceItem, fence);
            }
        }

        return null;
    }

    public FenceItemConfig AddDesktopItem(string path)
    {
        var identity = ShellItemIdentity.FromFileSystemPath(path);
        var existingItem = DesktopItems.FirstOrDefault(item => ShellItemIdentityComparer.Equals(item.ShellIdentity, identity));
        if (existingItem is not null)
        {
            return existingItem;
        }

        foreach (var fence in Fences)
        {
            var fencedItem = fence.Items.FirstOrDefault(item => ShellItemIdentityComparer.Equals(item.ShellIdentity, identity));
            if (fencedItem is not null)
            {
                return fencedItem;
            }
        }

        var item = new FenceItemConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = Directory.Exists(path) ? "folder" : "file",
            Path = path,
            ShellIdentity = identity,
            DisplayName = DesktopItemNames.FromPath(path)
        };
        ApplyDesktopItemLayout(item, DesktopItems.Count);
        DesktopItems.Add(item);
        if (AutoArrangeLooseDesktopIcons)
        {
            ArrangeLooseDesktopItems(markLayoutRevision: false);
        }
        MarkVirtualDesktopLayoutChanged();
        return item;
    }

    public bool RemoveItem(string fenceId, string itemId)
    {
        var fence = Fences.FirstOrDefault(item => item.Id == fenceId);
        return fence?.RemoveItem(itemId) == true;
    }

    public bool MoveDesktopItemToFence(
        string targetFenceId,
        string desktopItemId,
        out FenceItemConfig? targetItem)
    {
        targetItem = null;
        var targetFence = Fences.FirstOrDefault(fence => fence.Id == targetFenceId);
        var sourceItem = DesktopItems.FirstOrDefault(item => item.Id == desktopItemId);
        if (targetFence is null || sourceItem is null)
        {
            return false;
        }

        var existing = targetFence.Items.FirstOrDefault(item =>
            ShellItemIdentityComparer.Equals(item.ShellIdentity, sourceItem.ShellIdentity));
        if (existing is not null)
        {
            if (!DesktopItems.Remove(sourceItem))
            {
                return false;
            }

            targetItem = existing;
            CompleteDesktopItemRemoval();
            return true;
        }

        if (!targetFence.TryAddItem(sourceItem))
        {
            return false;
        }

        if (!DesktopItems.Remove(sourceItem))
        {
            targetFence.RemoveItem(sourceItem.Id);
            return false;
        }

        targetItem = sourceItem;
        CompleteDesktopItemRemoval();
        return true;
    }

    public bool MoveFenceItemToFence(
        string sourceFenceId,
        string sourceItemId,
        string targetFenceId,
        out FenceItemConfig? targetItem)
    {
        targetItem = null;
        var sourceFence = Fences.FirstOrDefault(fence => fence.Id == sourceFenceId);
        var targetFence = Fences.FirstOrDefault(fence => fence.Id == targetFenceId);
        if (sourceFence is null || targetFence is null || ReferenceEquals(sourceFence, targetFence))
        {
            return false;
        }

        var sourceItem = sourceFence.Items.FirstOrDefault(item => item.Id == sourceItemId);
        if (sourceItem is null)
        {
            return false;
        }

        var existing = targetFence.Items.FirstOrDefault(item =>
            ShellItemIdentityComparer.Equals(item.ShellIdentity, sourceItem.ShellIdentity));
        if (existing is not null)
        {
            if (!sourceFence.RemoveItem(sourceItem.Id))
            {
                return false;
            }

            targetItem = existing;
            MarkVirtualDesktopLayoutChanged();
            return true;
        }

        if (!targetFence.TryAddItem(sourceItem))
        {
            return false;
        }

        if (!sourceFence.RemoveItem(sourceItem.Id))
        {
            targetFence.RemoveItem(sourceItem.Id);
            return false;
        }

        targetItem = sourceItem;
        MarkVirtualDesktopLayoutChanged();
        return true;
    }

    private void CompleteDesktopItemRemoval()
    {
        if (AutoArrangeLooseDesktopIcons)
        {
            ArrangeLooseDesktopItems(markLayoutRevision: false);
        }

        MarkVirtualDesktopLayoutChanged();
    }

    public void UpdateItemIdentity(
        FenceItemConfig item,
        ShellItemIdentity identity,
        string displayName)
    {
        var oldPath = item.Path;
        var layout = FindDesktopItemLayout(item);
        item.ShellIdentity = identity.Clone();
        item.Path = identity.FileSystemPath ?? identity.ParsingName;
        item.DisplayName = displayName;

        if (layout is not null)
        {
            layout.Path = item.Path;
            layout.ShellIdentity = identity.Clone();
        }

        foreach (var duplicateLayout in _config.DesktopItemLayouts
            .Where(candidate =>
                !ReferenceEquals(candidate, layout) &&
                (ShellItemIdentityComparer.Equals(candidate.ShellIdentity, identity) ||
                 string.Equals(candidate.Path, oldPath, StringComparison.OrdinalIgnoreCase)))
            .ToList())
        {
            _config.DesktopItemLayouts.Remove(duplicateLayout);
        }
    }

    public bool MoveItemToDesktop(string fenceId, string itemId)
    {
        return MoveItemToDesktop(fenceId, itemId, null);
    }

    public bool MoveItemToDesktop(string fenceId, string itemId, FenceBounds? canvasBounds)
    {
        var fence = Fences.FirstOrDefault(item => item.Id == fenceId);
        if (fence?.TryRemoveItem(itemId, out var removedItem) != true || removedItem is null)
        {
            return false;
        }

        var desktopItem = DesktopItems.FirstOrDefault(item =>
            ShellItemIdentityComparer.Equals(item.ShellIdentity, removedItem.ShellIdentity));
        if (desktopItem is null)
        {
            desktopItem = new FenceItemConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = removedItem.Kind,
                Path = removedItem.Path,
                ShellIdentity = removedItem.ShellIdentity.Clone(),
                DisplayName = removedItem.DisplayName,
                CoverImagePath = removedItem.CoverImagePath
            };
            ApplyDesktopItemLayout(desktopItem, DesktopItems.Count);
            DesktopItems.Add(desktopItem);
        }

        if (canvasBounds is not null)
        {
            if (AutoArrangeLooseDesktopIcons)
            {
                MoveAutoArrangedDesktopItem(desktopItem, canvasBounds.Value);
            }
            else
            {
                SaveDesktopItemCanvasBounds(desktopItem, canvasBounds.Value);
            }
        }
        else
        {
            if (AutoArrangeLooseDesktopIcons)
            {
                ArrangeLooseDesktopItems(markLayoutRevision: false);
            }
            MarkVirtualDesktopLayoutChanged();
        }

        return true;
    }

    public bool MoveDesktopItem(string itemId, FenceBounds canvasBounds)
    {
        var item = DesktopItems.FirstOrDefault(candidate => candidate.Id == itemId);
        if (item is null)
        {
            return false;
        }

        if (AutoArrangeLooseDesktopIcons)
        {
            MoveAutoArrangedDesktopItem(item, canvasBounds);
            return true;
        }

        SaveDesktopItemCanvasBounds(item, canvasBounds);
        return true;
    }

    public bool RemoveDesktopItemByPath(string path)
    {
        var item = DesktopItems.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        var removed = item is not null && DesktopItems.Remove(item);
        if (removed)
        {
            if (AutoArrangeLooseDesktopIcons)
            {
                ArrangeLooseDesktopItems(markLayoutRevision: false);
            }
            MarkVirtualDesktopLayoutChanged();
        }

        return removed;
    }

    public bool RemoveItemByPath(string path)
    {
        var removed = false;
        foreach (var item in DesktopItems.Where(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            removed |= DesktopItems.Remove(item);
        }

        foreach (var fence in Fences)
        {
            var matchingItems = fence.Items
                .Where(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase))
                .Select(item => item.Id)
                .ToList();
            foreach (var itemId in matchingItems)
            {
                removed |= fence.RemoveItem(itemId);
            }
        }

        if (removed)
        {
            if (AutoArrangeLooseDesktopIcons)
            {
                ArrangeLooseDesktopItems(markLayoutRevision: false);
            }
            MarkVirtualDesktopLayoutChanged();
        }

        return removed;
    }

    public bool SyncDesktopItems(IEnumerable<FenceItemConfig> scannedDesktopItems)
    {
        var items = scannedDesktopItems.ToList();
        var knownPaths = AllItems().Select(item => item.Path).ToArray();
        var existingPaths = knownPaths
            .Where(PathExists)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return SyncDesktopItems(new DesktopScanResult(items, existingPaths));
    }

    public bool SyncDesktopItems(DesktopScanResult scanResult)
    {
        var changed = false;
        var scannedItems = scanResult.Items;
        foreach (var item in scannedItems)
        {
            ShellItemIdentityComparer.Ensure(item);
        }

        var scannedIdentities = scannedItems
            .Select(ShellItemIdentityComparer.EffectiveName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fencedIdentities = Fences
            .SelectMany(fence => fence.Items)
            .Select(ShellItemIdentityComparer.EffectiveName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var item in DesktopItems.Where(item =>
            !scannedIdentities.Contains(ShellItemIdentityComparer.EffectiveName(item)) ||
            fencedIdentities.Contains(ShellItemIdentityComparer.EffectiveName(item))).ToList())
        {
            changed |= DesktopItems.Remove(item);
        }

        foreach (var fence in Fences)
        {
            foreach (var item in fence.Items
                .Where(item =>
                    !scannedIdentities.Contains(ShellItemIdentityComparer.EffectiveName(item)) &&
                    !scanResult.ExistingKnownPaths.Contains(item.Path))
                .Select(item => item.Id)
                .ToList())
            {
                changed |= fence.RemoveItem(item);
            }
        }

        var virtualIdentities = DesktopItems
            .Select(ShellItemIdentityComparer.EffectiveName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var desktopItemsByIdentity = DesktopItems
            .GroupBy(ShellItemIdentityComparer.EffectiveName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var item in scannedItems)
        {
            var identityKey = ShellItemIdentityComparer.EffectiveName(item);
            if (fencedIdentities.Contains(identityKey))
            {
                continue;
            }

            if (desktopItemsByIdentity.TryGetValue(identityKey, out var existingItem))
            {
                changed |= UpdateItem(existingItem, item);
                continue;
            }

            if (virtualIdentities.Contains(identityKey))
            {
                continue;
            }

            DesktopItems.Add(new FenceItemConfig
            {
                Id = item.Id,
                Kind = item.Kind,
                Path = item.Path,
                ShellIdentity = item.ShellIdentity.Clone(),
                DisplayName = item.DisplayName,
                CoverImagePath = item.CoverImagePath
            });
            ApplyDesktopItemLayout(DesktopItems[^1], DesktopItems.Count - 1);
            changed = true;
            virtualIdentities.Add(identityKey);
            desktopItemsByIdentity[identityKey] = DesktopItems[^1];
        }

        if (changed)
        {
            if (AutoArrangeLooseDesktopIcons)
            {
                ArrangeLooseDesktopItems(markLayoutRevision: false);
            }
            MarkVirtualDesktopLayoutChanged();
        }

        return changed;
    }

    public IReadOnlyList<string> GetKnownItemPaths()
    {
        return AllItems()
            .Select(item => item.Path)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void ResetVirtualDesktopLayout(IEnumerable<FenceItemConfig> scannedDesktopItems)
    {
        _config.Fences.Clear();
        _config.DesktopItemLayouts.Clear();

        var defaultFence = new FenceConfig
        {
            Id = "default",
            Title = "默认分区",
            MonitorId = _desktopLayout?.PrimaryMonitorId ?? "primary",
            IconSize = _config.Theme.DefaultIconSize,
            ShowLabels = _config.Theme.DefaultShowLabels
        };
        _config.Fences.Add(defaultFence);

        Fences.Clear();
        var fenceViewModel = new FenceViewModel(defaultFence);
        fenceViewModel.SetNativeDesktopMetrics(
            LooseDesktopIconPixels,
            LooseDesktopItemWidth,
            LooseDesktopItemHeight);
        if (_desktopLayout is not null)
        {
            fenceViewModel.SetCanvasBounds(MonitorLayoutService.ToCanvasBounds(defaultFence, _desktopLayout));
        }

        Fences.Add(fenceViewModel);

        DesktopItems.Clear();
        foreach (var scannedItem in scannedDesktopItems)
        {
            ShellItemIdentityComparer.Ensure(scannedItem);
            var item = new FenceItemConfig
            {
                Id = scannedItem.Id,
                Kind = scannedItem.Kind,
                Path = scannedItem.Path,
                ShellIdentity = scannedItem.ShellIdentity.Clone(),
                DisplayName = scannedItem.DisplayName,
                CoverImagePath = scannedItem.CoverImagePath
            };
            ApplyDesktopItemLayout(item, DesktopItems.Count);
            DesktopItems.Add(item);
        }

        if (AutoArrangeLooseDesktopIcons)
        {
            ArrangeLooseDesktopItems(markLayoutRevision: false);
        }
        MarkVirtualDesktopLayoutChanged();
    }

    public bool ConstrainFences(double desktopWidth, double desktopHeight)
    {
        var changed = false;
        foreach (var fence in Fences)
        {
            changed |= SetFenceBounds(
                fence,
                fence.CanvasX,
                fence.CanvasY,
                fence.Width,
                fence.Height,
                desktopWidth,
                desktopHeight,
                enableSnap: false);
        }

        for (var index = 0; index < DesktopItems.Count; index++)
        {
            ApplyDesktopItemLayout(DesktopItems[index], index);
        }

        return changed;
    }

    public bool ApplyDesktopLayout(DesktopLayout layout)
    {
        var isTemporaryLayout = IsTemporaryMonitorObservation(layout);
        _desktopLayout = isTemporaryLayout
            ? StabilizeTemporaryDesktopLayout(layout)
            : layout;
        RefreshNativeDesktopVisualMetricsCore(_desktopLayout.RootDpiScale);
        if (isTemporaryLayout)
        {
            ApplyRuntimeDesktopLayout(_desktopLayout);
            return false;
        }

        var changed = RemapSavedSingleMonitorPrimary(layout);
        changed |= IsMonitorLayoutChanged(layout);
        MonitorLayoutService.CopyToConfig(layout, _config.MonitorLayout);

        foreach (var fence in Fences)
        {
            var config = FindFenceConfig(fence);
            if (config is null)
            {
                continue;
            }

            var original = new
            {
                config.MonitorId,
                config.X,
                config.Y,
                config.Width,
                config.Height,
                fence.CanvasX,
                fence.CanvasY
            };
            var canvasBounds = MonitorLayoutService.ToCanvasBounds(config, layout);
            MonitorLayoutService.SaveCanvasBounds(config, canvasBounds, layout);
            canvasBounds = MonitorLayoutService.ToCanvasBounds(config, layout);
            fence.SetCanvasBounds(canvasBounds);

            changed |=
                !string.Equals(original.MonitorId, config.MonitorId, StringComparison.OrdinalIgnoreCase) ||
                Math.Abs(original.X - config.X) >= 0.1 ||
                Math.Abs(original.Y - config.Y) >= 0.1 ||
                Math.Abs(original.Width - config.Width) >= 0.1 ||
                Math.Abs(original.Height - config.Height) >= 0.1 ||
                Math.Abs(original.CanvasX - fence.CanvasX) >= 0.1 ||
                Math.Abs(original.CanvasY - fence.CanvasY) >= 0.1;
        }

        for (var index = 0; index < DesktopItems.Count; index++)
        {
            var item = DesktopItems[index];
            var original = new { item.MonitorId, item.X, item.Y, item.CanvasX, item.CanvasY };
            ApplyDesktopItemLayout(item, index);
            changed |=
                !string.Equals(original.MonitorId, item.MonitorId, StringComparison.OrdinalIgnoreCase) ||
                Math.Abs(original.X - item.X) >= 0.1 ||
                Math.Abs(original.Y - item.Y) >= 0.1 ||
                Math.Abs(original.CanvasX - item.CanvasX) >= 0.1 ||
                Math.Abs(original.CanvasY - item.CanvasY) >= 0.1;
        }

        if (RepairCollidingDesktopItemLayouts())
        {
            changed = true;
            for (var index = 0; index < DesktopItems.Count; index++)
            {
                ApplyDesktopItemLayout(DesktopItems[index], index);
            }
        }

        if (changed)
        {
            MarkVirtualDesktopLayoutChanged();
        }

        return changed;
    }

    public bool SetFenceBounds(
        FenceViewModel fence,
        double x,
        double y,
        double width,
        double height,
        double desktopWidth,
        double desktopHeight,
        bool enableSnap = true,
        FenceSnapMode snapMode = FenceSnapMode.Move,
        FenceSnapState? snapState = null)
    {
        return SetFenceBoundsCore(
            fence,
            x,
            y,
            width,
            height,
            desktopWidth,
            desktopHeight,
            enableSnap,
            snapMode,
            commit: true,
            snapState: snapState);
    }

    public bool PreviewFenceBounds(
        FenceViewModel fence,
        double x,
        double y,
        double width,
        double height,
        double desktopWidth,
        double desktopHeight,
        FenceSnapMode snapMode,
        FenceSnapState? snapState = null)
    {
        return SetFenceBoundsCore(
            fence,
            x,
            y,
            width,
            height,
            desktopWidth,
            desktopHeight,
            enableSnap: true,
            snapMode: snapMode,
            commit: false,
            snapState: snapState);
    }

    private bool SetFenceBoundsCore(
        FenceViewModel fence,
        double x,
        double y,
        double width,
        double height,
        double desktopWidth,
        double desktopHeight,
        bool enableSnap,
        FenceSnapMode snapMode,
        bool commit,
        FenceSnapState? snapState = null)
    {
        var requestedBounds = new FenceBounds(x, y, width, height);
        var config = FindFenceConfig(fence);
        var monitorSnapContext = enableSnap && _desktopLayout is not null && config is not null
            ? CreateMonitorSnapContext(config, requestedBounds, snapMode)
            : null;
        var siblingBounds = GetSiblingBounds(fence, monitorSnapContext);
        FenceBounds bounds;
        if (enableSnap)
        {
            var snapRequest = monitorSnapContext is null
                ? requestedBounds
                : DesktopCoordinateMapper.CanvasToMonitorLocalDip(
                    requestedBounds,
                    monitorSnapContext.Value.Monitor,
                    _desktopLayout!);
            var snapWidth = monitorSnapContext?.Monitor.DipWidth ?? desktopWidth;
            var snapHeight = monitorSnapContext?.Monitor.DipHeight ?? desktopHeight;
            var snapOptions = monitorSnapContext is { } context
                ? new FenceSnapOptions(
                    DesktopEdgeDistance: 12 / context.Monitor.DpiScale,
                    FenceEdgeDistance: 10 / context.Monitor.DpiScale)
                : null;
            var snapResult = FenceSnapService.AdjustWithGuides(
                snapRequest,
                snapWidth,
                snapHeight,
                siblingBounds,
                snapOptions,
                mode: snapMode,
                state: snapState);
            bounds = snapResult.Bounds;
            if (monitorSnapContext is not null)
            {
                bounds = DesktopCoordinateMapper.MonitorLocalDipToCanvas(
                    bounds,
                    monitorSnapContext.Value.Monitor,
                    _desktopLayout!);
                ReplaceSnapGuides(OffsetSnapGuides(snapResult.Guides, monitorSnapContext.Value, _desktopLayout!));
            }
            else
            {
                ReplaceSnapGuides(snapResult.Guides);
            }
        }
        else
        {
            bounds = FenceBoundary.Clamp(x, y, width, height, desktopWidth, desktopHeight);
            ClearSnapGuides();
        }

        var changed =
            Math.Abs(fence.CanvasX - bounds.X) >= 0.1 ||
            Math.Abs(fence.CanvasY - bounds.Y) >= 0.1 ||
            Math.Abs(fence.Width - bounds.Width) >= 0.1 ||
            Math.Abs(fence.Height - bounds.Height) >= 0.1;

        fence.VisualState.IsSnapHighlighted = enableSnap && BoundsDiffer(requestedBounds, bounds);
        if (!commit)
        {
            fence.SetPreviewCanvasBounds(bounds);
            return changed;
        }

        if (_desktopLayout is not null && config is not null)
        {
            if (snapMode == FenceSnapMode.Resize)
            {
                var currentMonitor = _desktopLayout.FindWorkArea(config.MonitorId) ?? _desktopLayout.FindPrimaryWorkArea();
                var relativeBounds = DesktopCoordinateMapper.CanvasToMonitorLocalDip(bounds, currentMonitor, _desktopLayout);
                config.X = relativeBounds.X;
                config.Y = relativeBounds.Y;
                config.Width = relativeBounds.Width;
                config.Height = relativeBounds.Height;
                fence.SetCanvasBounds(bounds);
            }
            else
            {
                MonitorLayoutService.SaveCanvasBounds(config, bounds, _desktopLayout);
                var canvasBounds = MonitorLayoutService.ToCanvasBounds(config, _desktopLayout);
                fence.SetCanvasBounds(canvasBounds);
                changed |= BoundsDiffer(bounds, canvasBounds);
            }
        }
        else
        {
            fence.Width = bounds.Width;
            fence.Height = bounds.Height;
            fence.X = bounds.X;
            fence.Y = bounds.Y;
            fence.SetCanvasBounds(bounds);
        }

        return changed;
    }

    private bool IsTemporaryMonitorObservation(DesktopLayout layout)
    {
        var savedLayout = _config.MonitorLayout;
        return savedLayout.WorkAreas.Count > layout.WorkAreas.Count ||
            savedLayout.IdentityVersion >= LegacyMonitorIdentityMigration.CurrentIdentityVersion &&
            savedLayout.WorkAreas.Any(saved => layout.FindWorkArea(saved.MonitorId) is null);
    }

    private DesktopLayout StabilizeTemporaryDesktopLayout(DesktopLayout layout)
    {
        var savedPrimaryMonitorId = _config.MonitorLayout.PrimaryMonitorId;
        if (layout.FindWorkArea(savedPrimaryMonitorId) is null)
        {
            return layout;
        }

        return new DesktopLayout(
            savedPrimaryMonitorId,
            layout.WorkAreas
                .Select(area => area with
                {
                    IsPrimary = string.Equals(area.MonitorId, savedPrimaryMonitorId, StringComparison.OrdinalIgnoreCase)
                })
                .ToList(),
            layout.VirtualBounds,
            layout.PhysicalVirtualBounds,
            layout.RootDpiScale);
    }

    private void ApplyRuntimeDesktopLayout(DesktopLayout layout)
    {
        foreach (var fence in Fences)
        {
            if (FindFenceConfig(fence) is { } config)
            {
                fence.SetCanvasBounds(MonitorLayoutService.ToCanvasBounds(config, layout));
            }
        }

        for (var index = 0; index < DesktopItems.Count; index++)
        {
            ApplyRuntimeDesktopItemLayout(DesktopItems[index], index);
        }
    }

    private void ApplyRuntimeDesktopItemLayout(FenceItemConfig item, int index)
    {
        var layout = FindDesktopItemLayout(item) ?? CreateDefaultDesktopItemLayout(item, index);
        item.MonitorId = layout.MonitorId;
        item.X = layout.X;
        item.Y = layout.Y;
        item.Width = layout.Width;
        item.Height = layout.Height;
        var canvasBounds = MonitorLayoutService.ToCanvasBounds(CreateLayoutFence(layout), _desktopLayout!);
        item.CanvasX = canvasBounds.X;
        item.CanvasY = canvasBounds.Y;
    }

    private bool RemapSavedSingleMonitorPrimary(DesktopLayout layout)
    {
        var savedLayout = _config.MonitorLayout;
        if (savedLayout.WorkAreas.Count != 1 ||
            layout.WorkAreas.Count <= 1 ||
            string.Equals(savedLayout.PrimaryMonitorId, layout.PrimaryMonitorId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var savedMonitorId = savedLayout.PrimaryMonitorId;
        var currentPrimaryId = layout.PrimaryMonitorId;
        var changed = false;
        foreach (var fence in _config.Fences.Where(fence =>
            string.Equals(fence.MonitorId, savedMonitorId, StringComparison.OrdinalIgnoreCase)))
        {
            fence.MonitorId = currentPrimaryId;
            changed = true;
        }

        foreach (var itemLayout in _config.DesktopItemLayouts.Where(item =>
            string.Equals(item.MonitorId, savedMonitorId, StringComparison.OrdinalIgnoreCase)))
        {
            itemLayout.MonitorId = currentPrimaryId;
            changed = true;
        }

        return changed;
    }

    private List<FenceBounds> GetSiblingBounds(FenceViewModel fence, MonitorSnapContext? context)
    {
        var siblings = Fences.Where(candidate => !ReferenceEquals(candidate, fence));
        if (context is not null)
        {
            siblings = siblings.Where(candidate =>
                FindFenceConfig(candidate) is { } config &&
                string.Equals(config.MonitorId, context.Value.Monitor.MonitorId, StringComparison.OrdinalIgnoreCase));
        }

        return siblings
            .Select(candidate => new FenceBounds(candidate.CanvasX, candidate.CanvasY, candidate.Width, candidate.Height))
            .Select(bounds => context is null
                ? bounds
                : DesktopCoordinateMapper.CanvasToMonitorLocalDip(bounds, context.Value.Monitor, _desktopLayout!))
            .ToList();
    }

    public void ClearSnapGuides()
    {
        if (ActiveSnapGuides.Count > 0)
        {
            ActiveSnapGuides.Clear();
        }
    }

    private IEnumerable<FenceItemConfig> AllItems()
    {
        foreach (var item in DesktopItems)
        {
            yield return item;
        }

        foreach (var item in Fences.SelectMany(fence => fence.Items))
        {
            yield return item;
        }
    }

    private static bool PathExists(string path)
    {
        return File.Exists(path) || Directory.Exists(path);
    }

    private static bool BoundsDiffer(FenceBounds left, FenceBounds right)
    {
        return
            Math.Abs(left.X - right.X) >= 0.1 ||
            Math.Abs(left.Y - right.Y) >= 0.1 ||
            Math.Abs(left.Width - right.Width) >= 0.1 ||
            Math.Abs(left.Height - right.Height) >= 0.1;
    }

    private FenceConfig? FindFenceConfig(FenceViewModel fence)
    {
        return _config.Fences.FirstOrDefault(item => item.Id == fence.Id);
    }

    private MonitorSnapContext? CreateMonitorSnapContext(
        FenceConfig config,
        FenceBounds requestedBounds,
        FenceSnapMode snapMode)
    {
        if (_desktopLayout is null)
        {
            return null;
        }

        var currentMonitor = _desktopLayout.FindWorkArea(config.MonitorId) ?? _desktopLayout.FindPrimaryWorkArea();
        var targetMonitor = snapMode == FenceSnapMode.Move
            ? SelectMoveTargetMonitor(currentMonitor, requestedBounds)
            : currentMonitor;
        return new MonitorSnapContext(
            targetMonitor,
            ToCanvasWorkArea(targetMonitor, _desktopLayout));
    }

    private MonitorWorkArea SelectMoveTargetMonitor(MonitorWorkArea currentMonitor, FenceBounds requestedBounds)
    {
        if (_desktopLayout is null)
        {
            return currentMonitor;
        }

        var currentCanvasBounds = ToCanvasWorkArea(currentMonitor, _desktopLayout);
        var centerX = requestedBounds.X + requestedBounds.Width / 2;
        var centerY = requestedBounds.Y + requestedBounds.Height / 2;
        if (ContainsPoint(currentCanvasBounds, centerX, centerY))
        {
            return currentMonitor;
        }

        return _desktopLayout.WorkAreas
            .FirstOrDefault(area => ContainsPoint(ToCanvasWorkArea(area, _desktopLayout), centerX, centerY)) ??
            currentMonitor;
    }

    private static bool ContainsPoint(FenceBounds bounds, double x, double y)
    {
        return x >= bounds.X &&
            x <= bounds.X + bounds.Width &&
            y >= bounds.Y &&
            y <= bounds.Y + bounds.Height;
    }

    private static FenceBounds ToCanvasWorkArea(MonitorWorkArea monitor, DesktopLayout layout)
    {
        return DesktopCoordinateMapper.GetMonitorCanvasBounds(monitor, layout);
    }

    private static IReadOnlyList<SnapGuide> OffsetSnapGuides(
        IReadOnlyList<SnapGuide> guides,
        MonitorSnapContext context,
        DesktopLayout layout)
    {
        var monitorCanvasBounds = context.CanvasBounds;
        var scale = context.Monitor.DpiScale / layout.RootDpiScale;
        return guides
            .Select(guide => guide with
            {
                Position = guide.Position * scale + (guide.Orientation == SnapGuideOrientation.Vertical
                    ? monitorCanvasBounds.X
                    : monitorCanvasBounds.Y),
                Length = guide.Length * scale
            })
            .ToList();
    }

    private void ApplyDesktopItemLayout(FenceItemConfig item, int index)
    {
        if (_desktopLayout is null)
        {
            item.CanvasX = item.X;
            item.CanvasY = item.Y;
            return;
        }

        var layout = FindDesktopItemLayout(item);
        if (layout is null)
        {
            layout = CreateDefaultDesktopItemLayout(item, index);
            _config.DesktopItemLayouts.Add(layout);
        }
        else
        {
            RepairOutOfBoundsDesktopItemLayout(layout, index);
        }

        item.MonitorId = layout.MonitorId;
        item.X = layout.X;
        item.Y = layout.Y;
        item.Width = layout.Width;
        item.Height = layout.Height;
        var canvasBounds = MonitorLayoutService.ToCanvasBounds(CreateLayoutFence(layout), _desktopLayout);
        item.CanvasX = canvasBounds.X;
        item.CanvasY = canvasBounds.Y;
    }

    private void SaveDesktopItemCanvasBounds(FenceItemConfig item, FenceBounds canvasBounds)
    {
        if (_desktopLayout is null)
        {
            item.X = canvasBounds.X;
            item.Y = canvasBounds.Y;
            item.Width = canvasBounds.Width;
            item.Height = canvasBounds.Height;
            item.CanvasX = canvasBounds.X;
            item.CanvasY = canvasBounds.Y;
            return;
        }

        var layout = FindDesktopItemLayout(item);
        if (layout is null)
        {
            layout = new DesktopItemLayoutConfig
            {
                Path = item.Path,
                ShellIdentity = item.ShellIdentity.Clone()
            };
            _config.DesktopItemLayouts.Add(layout);
        }

        var fence = CreateLayoutFence(layout);
        MonitorLayoutService.SaveCanvasBounds(fence, canvasBounds, _desktopLayout);
        layout.MonitorId = fence.MonitorId;
        layout.X = fence.X;
        layout.Y = fence.Y;
        layout.Width = fence.Width;
        layout.Height = fence.Height;
        layout.PositionResolved = true;
        ApplyDesktopItemLayout(item, DesktopItems.IndexOf(item));
        MarkVirtualDesktopLayoutChanged();
    }

    private void MoveAutoArrangedDesktopItem(
        FenceItemConfig item,
        FenceBounds requestedCanvasBounds)
    {
        if (_desktopLayout is null)
        {
            SaveDesktopItemCanvasBounds(item, requestedCanvasBounds);
            return;
        }

        if (DesktopItems.IndexOf(item) < 0)
        {
            return;
        }

        var requestedCenterX = requestedCanvasBounds.X + requestedCanvasBounds.Width / 2;
        var requestedCenterY = requestedCanvasBounds.Y + requestedCanvasBounds.Height / 2;
        var targetMonitor = _desktopLayout.WorkAreas
            .Select(index =>
            {
                var canvas = DesktopCoordinateMapper.GetMonitorCanvasBounds(index, _desktopLayout);
                var dx = requestedCenterX < canvas.X
                    ? canvas.X - requestedCenterX
                    : requestedCenterX > canvas.X + canvas.Width
                        ? requestedCenterX - canvas.X - canvas.Width
                        : 0;
                var dy = requestedCenterY < canvas.Y
                    ? canvas.Y - requestedCenterY
                    : requestedCenterY > canvas.Y + canvas.Height
                        ? requestedCenterY - canvas.Y - canvas.Height
                        : 0;
                return (Monitor: index, Distance: dx * dx + dy * dy);
            })
            .OrderBy(candidate => candidate.Distance)
            .ThenByDescending(candidate => candidate.Monitor.IsPrimary)
            .First()
            .Monitor;
        var layout = FindDesktopItemLayout(item);
        if (layout is null)
        {
            layout = CreateDefaultDesktopItemLayout(item, DesktopItems.IndexOf(item));
            _config.DesktopItemLayouts.Add(layout);
        }

        var monitorChanged = !string.Equals(
            layout.MonitorId,
            targetMonitor.MonitorId,
            StringComparison.OrdinalIgnoreCase);
        layout.MonitorId = targetMonitor.MonitorId;
        var targetGroup = DesktopItems
            .Where(candidate =>
                !ReferenceEquals(candidate, item) &&
                string.Equals(
                    FindDesktopItemLayout(candidate)?.MonitorId,
                    targetMonitor.MonitorId,
                    StringComparison.OrdinalIgnoreCase))
            .ToList();
        var targetSlot = Enumerable.Range(0, targetGroup.Count + 1)
            .Select(index =>
            {
                var placement = CreateDesktopItemPlacement(targetMonitor, index);
                var canvas = MonitorLayoutService.ToCanvasBounds(
                    CreateLayoutFence(placement),
                    _desktopLayout);
                var dx = requestedCenterX - (canvas.X + canvas.Width / 2);
                var dy = requestedCenterY - (canvas.Y + canvas.Height / 2);
                return (Index: index, Distance: dx * dx + dy * dy);
            })
            .OrderBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Index)
            .First()
            .Index;
        var orderedItems = GetDefaultDesktopItemMonitorOrder()
            .SelectMany(monitor =>
            {
                var group = DesktopItems
                    .Where(candidate => string.Equals(
                        FindDesktopItemLayout(candidate)?.MonitorId,
                        monitor.MonitorId,
                        StringComparison.OrdinalIgnoreCase))
                    .Where(candidate => !ReferenceEquals(candidate, item))
                    .ToList();
                if (string.Equals(monitor.MonitorId, targetMonitor.MonitorId, StringComparison.OrdinalIgnoreCase))
                {
                    group.Insert(Math.Min(targetSlot, group.Count), item);
                }

                return group;
            })
            .ToList();
        var orderChanged = !DesktopItems.SequenceEqual(orderedItems);
        for (var index = 0; index < orderedItems.Count; index++)
        {
            var currentIndex = DesktopItems.IndexOf(orderedItems[index]);
            if (currentIndex != index)
            {
                DesktopItems.Move(currentIndex, index);
            }
        }

        var layoutChanged = ArrangeLooseDesktopItems(markLayoutRevision: false);
        if (monitorChanged || orderChanged || layoutChanged)
        {
            MarkVirtualDesktopLayoutChanged();
        }
    }

    private DesktopItemLayoutConfig? FindDesktopItemLayout(FenceItemConfig item)
    {
        return _config.DesktopItemLayouts.FirstOrDefault(layout =>
            ShellItemIdentityComparer.Equals(layout.ShellIdentity, item.ShellIdentity) ||
            string.Equals(layout.Path, item.Path, StringComparison.OrdinalIgnoreCase));
    }

    private DesktopItemLayoutConfig CreateDefaultDesktopItemLayout(FenceItemConfig item, int index)
    {
        var placement = CreateDefaultDesktopItemPlacement(index);
        var monitor = _desktopLayout?.FindWorkArea(placement.MonitorId);
        return new DesktopItemLayoutConfig
        {
            Path = item.Path,
            ShellIdentity = item.ShellIdentity.Clone(),
            MonitorId = placement.MonitorId,
            X = placement.X,
            Y = placement.Y,
            Width = monitor is null ? DesktopItemWidth : GetDesktopItemWidth(monitor),
            Height = monitor is null ? DesktopItemHeight : GetDesktopItemHeight(monitor),
            PositionResolved = false
        };
    }

    private DesktopItemLayoutConfig CreateDefaultDesktopItemPlacement(int index)
    {
        if (_desktopLayout is null)
        {
            return new DesktopItemLayoutConfig
            {
                MonitorId = "primary",
                X = DesktopItemDefaultLeft,
                Y = DesktopItemDefaultTop
            };
        }

        var monitors = GetDefaultDesktopItemMonitorOrder().ToList();
        var remaining = Math.Max(0, index);
        for (var monitorIndex = 0; monitorIndex < monitors.Count; monitorIndex++)
        {
            var monitor = monitors[monitorIndex];
            var rows = GetDefaultDesktopItemRows(monitor);
            var columns = GetDefaultDesktopItemColumns(monitor);
            var capacity = rows * columns;
            var isLastMonitor = monitorIndex == monitors.Count - 1;
            if (!isLastMonitor && remaining >= capacity)
            {
                remaining -= capacity;
                continue;
            }

            return new DesktopItemLayoutConfig
            {
                MonitorId = monitor.MonitorId,
                X = DesktopItemDefaultLeft + remaining / rows * GetDesktopItemColumnStep(monitor),
                Y = DesktopItemDefaultTop + remaining % rows * GetDesktopItemRowStep(monitor)
            };
        }

        return new DesktopItemLayoutConfig
        {
            MonitorId = _desktopLayout.PrimaryMonitorId,
            X = DesktopItemDefaultLeft,
            Y = DesktopItemDefaultTop
        };
    }

    private IEnumerable<MonitorWorkArea> GetDefaultDesktopItemMonitorOrder()
    {
        if (_desktopLayout is null)
        {
            yield break;
        }

        var primary = _desktopLayout.FindPrimaryWorkArea();
        yield return primary;

        foreach (var monitor in _desktopLayout.WorkAreas
            .Where(area => !string.Equals(area.MonitorId, primary.MonitorId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(area => area.X)
            .ThenBy(area => area.Y))
        {
            yield return monitor;
        }
    }

    private int GetDefaultDesktopItemRows(MonitorWorkArea monitor)
    {
        var availableHeight =
            monitor.DipHeight -
            DesktopItemDefaultTop -
            DesktopItemBottomInset -
            GetDesktopItemHeight(monitor);
        return Math.Max(1, (int)Math.Floor(availableHeight / GetDesktopItemRowStep(monitor)) + 1);
    }

    private DesktopItemLayoutConfig CreateDesktopItemPlacement(MonitorWorkArea monitor, int index)
    {
        var rows = GetDefaultDesktopItemRows(monitor);
        var safeIndex = Math.Max(0, index);
        return new DesktopItemLayoutConfig
        {
            MonitorId = monitor.MonitorId,
            X = DesktopItemDefaultLeft + safeIndex / rows * GetDesktopItemColumnStep(monitor),
            Y = DesktopItemDefaultTop + safeIndex % rows * GetDesktopItemRowStep(monitor)
        };
    }

    private int GetDefaultDesktopItemColumns(MonitorWorkArea monitor)
    {
        var availableWidth =
            monitor.DipWidth -
            DesktopItemDefaultLeft * 2 -
            GetDesktopItemWidth(monitor);
        return Math.Max(1, (int)Math.Floor(availableWidth / GetDesktopItemColumnStep(monitor)) + 1);
    }

    private double GetDesktopItemColumnStep(MonitorWorkArea monitor)
    {
        var pixels = _config.NativeDesktopLayout.CellWidthPixels;
        return pixels is >= 32 and <= 512
            ? pixels / Math.Max(monitor.DpiScale, 0.01)
            : DesktopItemColumnStep;
    }

    private double GetDesktopItemRowStep(MonitorWorkArea monitor)
    {
        var pixels = _config.NativeDesktopLayout.CellHeightPixels;
        return pixels is >= 32 and <= 512
            ? pixels / Math.Max(monitor.DpiScale, 0.01)
            : DesktopItemRowStep;
    }

    private double GetDesktopItemWidth(MonitorWorkArea monitor)
    {
        return Math.Max(16, GetDesktopItemColumnStep(monitor) - 8);
    }

    private double GetDesktopItemHeight(MonitorWorkArea monitor)
    {
        return Math.Max(16, GetDesktopItemRowStep(monitor) - 12);
    }

    private void RepairOutOfBoundsDesktopItemLayout(DesktopItemLayoutConfig layout, int index)
    {
        if (_desktopLayout is null)
        {
            return;
        }

        var monitor = _desktopLayout.FindWorkArea(layout.MonitorId) ?? _desktopLayout.FindPrimaryWorkArea();
        var width = layout.Width > 0 ? layout.Width : DesktopItemWidth;
        var height = layout.Height > 0 ? layout.Height : DesktopItemHeight;
        var isOutsideWorkArea =
            layout.X < 0 ||
            layout.Y < 0 ||
            layout.X + width > monitor.DipWidth + 0.1 ||
            layout.Y + height > monitor.DipHeight + 0.1;
        if (!isOutsideWorkArea)
        {
            return;
        }

        var repaired = CreateDefaultDesktopItemPlacement(index);
        var repairedMonitor = _desktopLayout.FindWorkArea(repaired.MonitorId) ??
            _desktopLayout.FindPrimaryWorkArea();
        layout.MonitorId = repaired.MonitorId;
        layout.X = repaired.X;
        layout.Y = repaired.Y;
        layout.Width = GetDesktopItemWidth(repairedMonitor);
        layout.Height = GetDesktopItemHeight(repairedMonitor);
    }

    private bool RepairCollidingDesktopItemLayouts()
    {
        if (_desktopLayout is null)
        {
            return false;
        }

        var acceptedLayouts = new List<DesktopItemLayoutConfig>();
        var changed = false;
        foreach (var item in DesktopItems)
        {
            var layout = FindDesktopItemLayout(item);
            if (layout is null)
            {
                continue;
            }

            if (!acceptedLayouts.Any(accepted => DesktopItemLayoutsOverlap(accepted, layout)))
            {
                acceptedLayouts.Add(layout);
                continue;
            }

            var replacement = FindFirstAvailableDesktopItemPlacement(acceptedLayouts);
            if (replacement is null)
            {
                continue;
            }

            layout.MonitorId = replacement.MonitorId;
            layout.X = replacement.X;
            layout.Y = replacement.Y;
            var replacementMonitor = _desktopLayout.FindWorkArea(replacement.MonitorId) ??
                _desktopLayout.FindPrimaryWorkArea();
            layout.Width = GetDesktopItemWidth(replacementMonitor);
            layout.Height = GetDesktopItemHeight(replacementMonitor);
            acceptedLayouts.Add(layout);
            changed = true;
        }

        return changed;
    }

    private DesktopItemLayoutConfig? FindFirstAvailableDesktopItemPlacement(
        IReadOnlyCollection<DesktopItemLayoutConfig> occupiedLayouts)
    {
        var searchLimit = Math.Max(DesktopItems.Count * 4, 256);
        for (var index = 0; index < searchLimit; index++)
        {
            var placement = CreateDefaultDesktopItemPlacement(index);
            var monitor = _desktopLayout?.FindWorkArea(placement.MonitorId);
            placement.Width = monitor is null ? DesktopItemWidth : GetDesktopItemWidth(monitor);
            placement.Height = monitor is null ? DesktopItemHeight : GetDesktopItemHeight(monitor);
            if (!IsDesktopItemLayoutInsideWorkArea(placement) ||
                occupiedLayouts.Any(occupied => DesktopItemLayoutsOverlap(occupied, placement)))
            {
                continue;
            }

            return placement;
        }

        return null;
    }

    private bool IsDesktopItemLayoutInsideWorkArea(DesktopItemLayoutConfig layout)
    {
        if (_desktopLayout is null)
        {
            return false;
        }

        var monitor = _desktopLayout.FindWorkArea(layout.MonitorId);
        return monitor is not null &&
            layout.X >= 0 &&
            layout.Y >= 0 &&
            layout.X + layout.Width <= monitor.DipWidth + 0.1 &&
            layout.Y + layout.Height <= monitor.DipHeight + 0.1;
    }

    private static bool DesktopItemLayoutsOverlap(
        DesktopItemLayoutConfig left,
        DesktopItemLayoutConfig right)
    {
        if (!string.Equals(left.MonitorId, right.MonitorId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var leftWidth = left.Width > 0 ? left.Width : DesktopItemWidth;
        var leftHeight = left.Height > 0 ? left.Height : DesktopItemHeight;
        var rightWidth = right.Width > 0 ? right.Width : DesktopItemWidth;
        var rightHeight = right.Height > 0 ? right.Height : DesktopItemHeight;
        return left.X < right.X + rightWidth - 0.1 &&
            left.X + leftWidth > right.X + 0.1 &&
            left.Y < right.Y + rightHeight - 0.1 &&
            left.Y + leftHeight > right.Y + 0.1;
    }

    private static FenceConfig CreateLayoutFence(DesktopItemLayoutConfig layout)
    {
        return new FenceConfig
        {
            MonitorId = layout.MonitorId,
            X = layout.X,
            Y = layout.Y,
            Width = layout.Width,
            Height = layout.Height
        };
    }

    private bool IsMonitorLayoutChanged(DesktopLayout layout)
    {
        if (!string.Equals(_config.MonitorLayout.PrimaryMonitorId, layout.PrimaryMonitorId, StringComparison.OrdinalIgnoreCase) ||
            _config.MonitorLayout.WorkAreas.Count != layout.WorkAreas.Count)
        {
            return true;
        }

        foreach (var area in layout.WorkAreas)
        {
            var configured = _config.MonitorLayout.WorkAreas.FirstOrDefault(item =>
                string.Equals(item.MonitorId, area.MonitorId, StringComparison.OrdinalIgnoreCase));
            if (configured is null ||
                Math.Abs(configured.X - area.X) >= 0.1 ||
                Math.Abs(configured.Y - area.Y) >= 0.1 ||
                Math.Abs(configured.Width - area.Width) >= 0.1 ||
                Math.Abs(configured.Height - area.Height) >= 0.1 ||
                Math.Abs(configured.DpiScale - area.DpiScale) >= 0.01)
            {
                return true;
            }
        }

        return false;
    }

    private void ReplaceSnapGuides(IReadOnlyList<SnapGuide> guides)
    {
        if (ActiveSnapGuides.Count == guides.Count && ActiveSnapGuides.SequenceEqual(guides))
        {
            return;
        }

        ActiveSnapGuides.Clear();
        foreach (var guide in guides)
        {
            ActiveSnapGuides.Add(guide);
        }
    }

    private void RefreshNativeDesktopVisualMetricsCore(double rootDpiScale)
    {
        var scale = Math.Max(rootDpiScale, 0.01);
        var settings = _config.NativeDesktopLayout;
        var iconPixels = settings.IconPixels is >= 16 and <= 256 ? settings.IconPixels : 48;
        var cellWidthPixels = settings.CellWidthPixels is >= 32 and <= 512
            ? settings.CellWidthPixels
            : 94;
        var cellHeightPixels = settings.CellHeightPixels is >= 32 and <= 512
            ? settings.CellHeightPixels
            : 112;
        var iconDips = iconPixels / scale;
        var itemWidthDips = Math.Max(iconDips + 8, cellWidthPixels / scale - 8);
        var itemHeightDips = Math.Max(iconDips + 34, cellHeightPixels / scale - 8);

        LooseDesktopIconPixels = iconDips;
        LooseDesktopItemWidth = itemWidthDips;
        LooseDesktopItemHeight = itemHeightDips;
        foreach (var fence in Fences)
        {
            fence.SetNativeDesktopMetrics(iconDips, itemWidthDips, itemHeightDips);
        }
    }

    private void SetVisualMetric(
        ref double field,
        double value,
        [CallerMemberName] string? propertyName = null)
    {
        if (Math.Abs(field - value) < 0.1)
        {
            return;
        }

        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private static bool UpdateItem(FenceItemConfig target, FenceItemConfig source)
    {
        var changed = false;
        if (!string.Equals(target.Kind, source.Kind, StringComparison.Ordinal))
        {
            target.Kind = source.Kind;
            changed = true;
        }

        if (!string.Equals(target.DisplayName, source.DisplayName, StringComparison.Ordinal))
        {
            target.DisplayName = source.DisplayName;
            changed = true;
        }

        if (!string.Equals(target.CoverImagePath, source.CoverImagePath, StringComparison.Ordinal))
        {
            target.CoverImagePath = source.CoverImagePath;
            changed = true;
        }

        if (!ShellItemIdentityComparer.Equals(target.ShellIdentity, source.ShellIdentity))
        {
            target.ShellIdentity = source.ShellIdentity.Clone();
            changed = true;
        }

        return changed;
    }

    private readonly record struct MonitorSnapContext(MonitorWorkArea Monitor, FenceBounds CanvasBounds);
}
