using System.Collections.ObjectModel;
using System.IO;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.ViewModels;

public sealed class MainViewModel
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

    public event Action? SelectionChanged;

    public MainViewModel(AppConfig config, IEnumerable<FenceItemConfig>? desktopItems = null)
    {
        _config = config;
        Fences = new ObservableCollection<FenceViewModel>(config.Fences.Select(fence => new FenceViewModel(fence)));
        DesktopItems = new ObservableCollection<FenceItemConfig>(desktopItems ?? []);
    }

    public ObservableCollection<FenceItemConfig> DesktopItems { get; }

    public ObservableCollection<FenceViewModel> Fences { get; }

    public ObservableCollection<SnapGuide> ActiveSnapGuides { get; } = [];

    public FenceViewModel AddFence()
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

        config.MonitorId = _desktopLayout?.PrimaryMonitorId ?? "primary";
        _config.Fences.Add(config);
        var fence = new FenceViewModel(config);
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

    public void RefreshFenceItemsFromConfig()
    {
        foreach (var fence in Fences)
        {
            var config = _config.Fences.FirstOrDefault(candidate => candidate.Id == fence.Id);
            if (config is null)
            {
                continue;
            }

            fence.Items.Clear();
            foreach (var item in FenceMemberLayoutEngine.OrderItems(config))
            {
                fence.Items.Add(item);
            }
        }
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
        var existingItem = DesktopItems.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        if (existingItem is not null)
        {
            return existingItem;
        }

        foreach (var fence in Fences)
        {
            var fencedItem = fence.Items.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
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
            DisplayName = DesktopItemNames.FromPath(path)
        };
        ApplyDesktopItemLayout(item, DesktopItems.Count);
        DesktopItems.Add(item);
        return item;
    }

    public bool RemoveItem(string fenceId, string itemId)
    {
        var fence = Fences.FirstOrDefault(item => item.Id == fenceId);
        return fence?.RemoveItem(itemId) == true;
    }

    public bool TransferFenceItem(string sourceFenceId, string itemId, string targetFenceId)
    {
        var source = Fences.FirstOrDefault(fence => fence.Id == sourceFenceId);
        var target = Fences.FirstOrDefault(fence => fence.Id == targetFenceId);
        var sourceItem = source?.Items.FirstOrDefault(candidate => candidate.Id == itemId);
        if (source is null || target is null || sourceItem is null || ReferenceEquals(source, target) ||
            target.Items.Any(candidate => string.Equals(
                NativeDesktopFenceLayoutService.ResolveIdentity(candidate),
                NativeDesktopFenceLayoutService.ResolveIdentity(sourceItem),
                StringComparison.OrdinalIgnoreCase)) ||
            !source.TryRemoveItem(itemId, out var item) || item is null)
        {
            return false;
        }

        target.AddExistingItem(item);
        return true;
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
            string.Equals(item.Path, removedItem.Path, StringComparison.OrdinalIgnoreCase));
        if (desktopItem is null)
        {
            desktopItem = new FenceItemConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = removedItem.Kind,
                Path = removedItem.Path,
                DisplayName = removedItem.DisplayName,
                CoverImagePath = removedItem.CoverImagePath
            };
            ApplyDesktopItemLayout(desktopItem, DesktopItems.Count);
            DesktopItems.Add(desktopItem);
        }

        if (canvasBounds is not null)
        {
            SaveDesktopItemCanvasBounds(desktopItem, canvasBounds.Value);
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

        SaveDesktopItemCanvasBounds(item, canvasBounds);
        return true;
    }

    public bool RemoveDesktopItemByPath(string path)
    {
        var item = DesktopItems.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        return item is not null && DesktopItems.Remove(item);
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
        var scannedPaths = scannedItems
            .Select(item => item.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fencedPaths = Fences
            .SelectMany(fence => fence.Items)
            .Select(item => item.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var item in DesktopItems.Where(item => !scannedPaths.Contains(item.Path) || fencedPaths.Contains(item.Path)).ToList())
        {
            changed |= DesktopItems.Remove(item);
        }

        foreach (var fence in Fences)
        {
            foreach (var item in fence.Items
                .Where(item => !scannedPaths.Contains(item.Path) && !scanResult.ExistingKnownPaths.Contains(item.Path))
                .Select(item => item.Id)
                .ToList())
            {
                changed |= fence.RemoveItem(item);
            }
        }

        var virtualPaths = DesktopItems
            .Select(item => item.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var desktopItemsByPath = DesktopItems
            .GroupBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var item in scannedItems)
        {
            if (fencedPaths.Contains(item.Path))
            {
                continue;
            }

            if (desktopItemsByPath.TryGetValue(item.Path, out var existingItem))
            {
                changed |= UpdateItem(existingItem, item);
                continue;
            }

            if (virtualPaths.Contains(item.Path))
            {
                continue;
            }

            DesktopItems.Add(new FenceItemConfig
            {
                Id = item.Id,
                Kind = item.Kind,
                Path = item.Path,
                DisplayName = item.DisplayName,
                CoverImagePath = item.CoverImagePath
            });
            ApplyDesktopItemLayout(DesktopItems[^1], DesktopItems.Count - 1);
            changed = true;
            virtualPaths.Add(item.Path);
            desktopItemsByPath[item.Path] = DesktopItems[^1];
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
        if (_desktopLayout is not null)
        {
            fenceViewModel.SetCanvasBounds(MonitorLayoutService.ToCanvasBounds(defaultFence, _desktopLayout));
        }

        Fences.Add(fenceViewModel);

        DesktopItems.Clear();
        foreach (var scannedItem in scannedDesktopItems)
        {
            var item = new FenceItemConfig
            {
                Id = scannedItem.Id,
                Kind = scannedItem.Kind,
                Path = scannedItem.Path,
                DisplayName = scannedItem.DisplayName,
                CoverImagePath = scannedItem.CoverImagePath
            };
            ApplyDesktopItemLayout(item, DesktopItems.Count);
            DesktopItems.Add(item);
        }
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

    public bool ApplyDesktopLayout(DesktopLayout layout, bool persistTopology = true)
    {
        if (!persistTopology)
        {
            _desktopLayout = layout;
            ApplyRuntimeDesktopLayout(layout);
            return false;
        }

        var isTemporaryLayout = IsTemporaryMonitorObservation(layout);
        _desktopLayout = isTemporaryLayout
            ? StabilizeTemporaryDesktopLayout(layout)
            : layout;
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

        return changed;
    }

    public bool ApplyStableMonitorTopology(DesktopLayout layout)
    {
        _desktopLayout = layout;
        if (IsTemporaryMonitorObservation(layout))
        {
            ApplyRuntimeDesktopLayout(layout);
            return false;
        }

        var changed = IsMonitorLayoutChanged(layout);
        MonitorLayoutService.CopyToConfig(layout, _config.MonitorLayout);
        ApplyRuntimeDesktopLayout(layout);
        return changed;
    }

    public void RestoreFencePreview(FenceViewModel fence, FenceBounds bounds)
    {
        fence.SetPreviewCanvasBounds(bounds);
        fence.VisualState.IsSnapHighlighted = false;
        ClearSnapGuides();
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
                    DesktopEdgeDistance: 12,
                    FenceEdgeDistance: 10)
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
        if (savedLayout.WorkAreas.Count > layout.WorkAreas.Count)
        {
            return true;
        }

        return savedLayout.WorkAreas.Count > 1 &&
            savedLayout.WorkAreas.Count == layout.WorkAreas.Count &&
            !string.Equals(savedLayout.PrimaryMonitorId, layout.PrimaryMonitorId, StringComparison.OrdinalIgnoreCase) &&
            layout.FindWorkArea(savedLayout.PrimaryMonitorId) is not null &&
            HasSameMonitorIds(savedLayout, layout);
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

    private static bool HasSameMonitorIds(MonitorLayoutConfig savedLayout, DesktopLayout layout)
    {
        var savedIds = savedLayout.WorkAreas
            .Select(area => area.MonitorId)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var currentIds = layout.WorkAreas
            .Select(area => area.MonitorId)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return savedIds.SequenceEqual(currentIds, StringComparer.OrdinalIgnoreCase);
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
        var layout = FindDesktopItemLayout(item.Path) ?? CreateDefaultDesktopItemLayout(item.Path, index);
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

        var layout = FindDesktopItemLayout(item.Path);
        if (layout is null)
        {
            layout = CreateDefaultDesktopItemLayout(item.Path, index);
            _config.DesktopItemLayouts.Add(layout);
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

        var layout = FindDesktopItemLayout(item.Path);
        if (layout is null)
        {
            layout = new DesktopItemLayoutConfig { Path = item.Path };
            _config.DesktopItemLayouts.Add(layout);
        }

        var fence = CreateLayoutFence(layout);
        MonitorLayoutService.SaveCanvasBounds(fence, canvasBounds, _desktopLayout);
        layout.MonitorId = fence.MonitorId;
        layout.X = fence.X;
        layout.Y = fence.Y;
        layout.Width = fence.Width;
        layout.Height = fence.Height;
        ApplyDesktopItemLayout(item, DesktopItems.IndexOf(item));
    }

    private DesktopItemLayoutConfig? FindDesktopItemLayout(string path)
    {
        return _config.DesktopItemLayouts.FirstOrDefault(layout =>
            string.Equals(layout.Path, path, StringComparison.OrdinalIgnoreCase));
    }

    private DesktopItemLayoutConfig CreateDefaultDesktopItemLayout(string path, int index)
    {
        var placement = CreateDefaultDesktopItemPlacement(index);
        return new DesktopItemLayoutConfig
        {
            Path = path,
            MonitorId = placement.MonitorId,
            X = placement.X,
            Y = placement.Y,
            Width = DesktopItemWidth,
            Height = DesktopItemHeight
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
                X = DesktopItemDefaultLeft + remaining / rows * DesktopItemColumnStep,
                Y = DesktopItemDefaultTop + remaining % rows * DesktopItemRowStep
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

    private static int GetDefaultDesktopItemRows(MonitorWorkArea monitor)
    {
        var availableHeight = monitor.Height - DesktopItemDefaultTop - DesktopItemBottomInset - DesktopItemHeight;
        return Math.Max(1, (int)Math.Floor(availableHeight / DesktopItemRowStep) + 1);
    }

    private static int GetDefaultDesktopItemColumns(MonitorWorkArea monitor)
    {
        var availableWidth = monitor.Width - DesktopItemDefaultLeft * 2 - DesktopItemWidth;
        return Math.Max(1, (int)Math.Floor(availableWidth / DesktopItemColumnStep) + 1);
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

        return changed;
    }

    private readonly record struct MonitorSnapContext(MonitorWorkArea Monitor, FenceBounds CanvasBounds);
}
