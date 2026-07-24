using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.ViewModels;

public sealed class FenceViewModel : INotifyPropertyChanged
{
    private readonly FenceConfig _config;
    private double _canvasX;
    private double _canvasY;
    private double _width;
    private double _height;
    private double _nativeIconPixels = 48;
    private double _nativeItemWidth = 86;
    private double _nativeItemMinHeight = 100;

    public FenceViewModel(FenceConfig config)
    {
        _config = config;
        _canvasX = config.X;
        _canvasY = config.Y;
        _width = config.Width;
        _height = config.Height;
        foreach (var item in config.Items)
        {
            ShellItemIdentityComparer.Ensure(item);
        }
        NormalizeDisplayNames();
        Items = new ObservableCollection<FenceItemConfig>(_config.Items);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id => _config.Id;

    public string MonitorId => _config.MonitorId;

    public string Title
    {
        get => _config.Title;
        set
        {
            if (_config.Title == value) return;
            _config.Title = value;
            OnPropertyChanged();
        }
    }

    public double X
    {
        get => _config.X;
        set
        {
            if (Math.Abs(_config.X - value) < 0.1) return;
            _config.X = value;
            OnPropertyChanged();
        }
    }

    public double Y
    {
        get => _config.Y;
        set
        {
            if (Math.Abs(_config.Y - value) < 0.1) return;
            _config.Y = value;
            OnPropertyChanged();
        }
    }

    public double CanvasX
    {
        get => _canvasX;
        private set
        {
            if (Math.Abs(_canvasX - value) < 0.1) return;
            _canvasX = value;
            OnPropertyChanged();
        }
    }

    public double CanvasY
    {
        get => _canvasY;
        private set
        {
            if (Math.Abs(_canvasY - value) < 0.1) return;
            _canvasY = value;
            OnPropertyChanged();
        }
    }

    public double Width
    {
        get => _width;
        set
        {
            var normalized = Math.Max(220, value);
            if (Math.Abs(_width - normalized) < 0.1 && Math.Abs(_config.Width - normalized) < 0.1) return;
            _width = normalized;
            _config.Width = normalized;
            OnPropertyChanged();
        }
    }

    public double Height
    {
        get => _height;
        set
        {
            var normalized = Math.Max(120, value);
            if (Math.Abs(_height - normalized) < 0.1 && Math.Abs(_config.Height - normalized) < 0.1) return;
            _height = normalized;
            _config.Height = normalized;
            OnPropertyChanged();
        }
    }

    public bool Collapsed
    {
        get => _config.Collapsed;
        private set
        {
            if (_config.Collapsed == value) return;
            _config.Collapsed = value;
            OnPropertyChanged();
        }
    }

    public string IconSize
    {
        get => _config.IconSize;
        private set
        {
            if (_config.IconSize == value) return;
            _config.IconSize = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IconPixels));
            OnPropertyChanged(nameof(ItemWidth));
            OnPropertyChanged(nameof(ItemMinHeight));
        }
    }

    public string ViewMode
    {
        get => _config.ViewMode;
        private set
        {
            if (_config.ViewMode == value) return;
            _config.ViewMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IconPixels));
            OnPropertyChanged(nameof(ItemWidth));
            OnPropertyChanged(nameof(ItemMinHeight));
        }
    }

    public double IconPixels => ViewMode switch
    {
        "cover-card" => IconSize switch
        {
            "small" => 64,
            "large" => 88,
            _ => 72
        },
        "wide-card" => IconSize switch
        {
            "small" => 48,
            "large" => 80,
            _ => 64
        },
        _ => _nativeIconPixels
    };

    public double ItemWidth => ViewMode switch
    {
        "cover-card" => IconSize switch
        {
            "small" => 112,
            "large" => 156,
            _ => 132
        },
        "wide-card" => IconSize switch
        {
            "small" => 164,
            "large" => 220,
            _ => 188
        },
        _ => _nativeItemWidth
    };

    public double ItemMinHeight => ViewMode switch
    {
        "cover-card" => IconSize switch
        {
            "small" => 108,
            "large" => 142,
            _ => 122
        },
        "wide-card" => IconSize switch
        {
            "small" => 74,
            "large" => 102,
            _ => 86
        },
        _ => _nativeItemMinHeight
    };

    public bool ShowLabels
    {
        get => _config.ShowLabels;
        private set
        {
            if (_config.ShowLabels == value) return;
            _config.ShowLabels = value;
            OnPropertyChanged();
        }
    }

    public string SortMode
    {
        get => _config.SortMode;
        private set
        {
            if (_config.SortMode == value) return;
            _config.SortMode = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<FenceItemConfig> Items { get; }

    public FenceDragVisualState VisualState { get; } = new();

    public void SetCanvasBounds(FenceBounds bounds)
    {
        SetPreviewCanvasBounds(bounds);
    }

    public void SetPreviewCanvasBounds(FenceBounds bounds)
    {
        SetPreviewDimension(ref _width, Math.Max(220, bounds.Width), nameof(Width));
        SetPreviewDimension(ref _height, Math.Max(120, bounds.Height), nameof(Height));
        CanvasX = bounds.X;
        CanvasY = bounds.Y;
    }

    private void SetPreviewDimension(ref double field, double value, string propertyName)
    {
        if (Math.Abs(field - value) < 0.1)
        {
            return;
        }

        field = value;
        OnPropertyChanged(propertyName);
    }

    public void ToggleCollapsed()
    {
        Collapsed = !Collapsed;
    }

    public void Rename(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }

        Title = title.Trim();
    }

    public void SetIconSize(string size)
    {
        if (size is not ("small" or "medium" or "large"))
        {
            return;
        }

        IconSize = size;
    }

    public void SetNativeDesktopMetrics(
        double iconPixels,
        double itemWidth,
        double itemMinHeight)
    {
        var normalizedIconPixels = Math.Max(16, iconPixels);
        var normalizedItemWidth = Math.Max(normalizedIconPixels + 8, itemWidth);
        var normalizedItemMinHeight = Math.Max(normalizedIconPixels + 28, itemMinHeight);
        var changed =
            Math.Abs(_nativeIconPixels - normalizedIconPixels) >= 0.1 ||
            Math.Abs(_nativeItemWidth - normalizedItemWidth) >= 0.1 ||
            Math.Abs(_nativeItemMinHeight - normalizedItemMinHeight) >= 0.1;
        if (!changed)
        {
            return;
        }

        _nativeIconPixels = normalizedIconPixels;
        _nativeItemWidth = normalizedItemWidth;
        _nativeItemMinHeight = normalizedItemMinHeight;
        OnPropertyChanged(nameof(IconPixels));
        OnPropertyChanged(nameof(ItemWidth));
        OnPropertyChanged(nameof(ItemMinHeight));
    }

    public void SetViewMode(string mode)
    {
        if (mode is not ("grid" or "compact" or "cover-card" or "wide-card"))
        {
            return;
        }

        ViewMode = mode;
    }

    public bool SetItemCover(string itemId, string coverImagePath)
    {
        if (!FenceItemCoverService.CanUseCoverPath(coverImagePath))
        {
            return false;
        }

        var item = _config.Items.FirstOrDefault(item => item.Id == itemId);
        if (item is null || string.Equals(item.CoverImagePath, coverImagePath, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        item.CoverImagePath = coverImagePath;
        return true;
    }

    public bool ClearItemCover(string itemId)
    {
        var item = _config.Items.FirstOrDefault(item => item.Id == itemId);
        if (item is null || string.IsNullOrWhiteSpace(item.CoverImagePath))
        {
            return false;
        }

        item.CoverImagePath = null;
        return true;
    }

    public void ToggleShowLabels()
    {
        ShowLabels = !ShowLabels;
    }

    public void SetSortMode(string mode)
    {
        if (mode is not ("manual" or "name" or "type" or "modifiedTime"))
        {
            return;
        }

        SortMode = mode;
        ApplySort();
    }

    public FenceItemConfig AddItem(string path)
    {
        var identity = ShellItemIdentity.FromFileSystemPath(path);
        var existing = Items.FirstOrDefault(item =>
            ShellItemIdentityComparer.Equals(item.ShellIdentity, identity));
        if (existing is not null)
        {
            return existing;
        }

        var item = new FenceItemConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = Directory.Exists(path) ? "folder" : "file",
            Path = path,
            ShellIdentity = identity,
            DisplayName = DesktopItemNames.FromPath(path)
        };

        TryAddItem(item);
        return item;
    }

    public bool TryAddItem(FenceItemConfig item)
    {
        ShellItemIdentityComparer.Ensure(item);
        if (Items.Any(candidate =>
            ShellItemIdentityComparer.Equals(candidate.ShellIdentity, item.ShellIdentity)))
        {
            return false;
        }

        _config.Items.Add(item);
        Items.Add(item);

        if (SortMode != "manual")
        {
            ApplySort();
        }

        return true;
    }

    public bool RemoveItem(string itemId)
    {
        return TryRemoveItem(itemId, out _);
    }

    public bool TryRemoveItem(string itemId, out FenceItemConfig? removedItem)
    {
        var item = _config.Items.FirstOrDefault(item => item.Id == itemId);
        if (item is null)
        {
            removedItem = null;
            return false;
        }

        _config.Items.Remove(item);
        Items.Remove(item);
        removedItem = item;
        return true;
    }

    public bool MoveItemBefore(string itemId, string? beforeItemId)
    {
        if (SortMode != "manual" || itemId == beforeItemId)
        {
            return false;
        }

        var item = _config.Items.FirstOrDefault(item => item.Id == itemId);
        if (item is null)
        {
            return false;
        }

        _config.Items.Remove(item);
        var targetIndex = string.IsNullOrWhiteSpace(beforeItemId)
            ? _config.Items.Count
            : _config.Items.FindIndex(candidate => candidate.Id == beforeItemId);
        if (targetIndex < 0)
        {
            targetIndex = _config.Items.Count;
        }

        _config.Items.Insert(targetIndex, item);
        Items.Clear();
        foreach (var configItem in _config.Items)
        {
            Items.Add(configItem);
        }

        return true;
    }

    private void ApplySort()
    {
        if (SortMode == "manual")
        {
            return;
        }

        var sorted = SortMode switch
        {
            "type" => _config.Items
                .OrderBy(item => item.Kind, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => Path.GetExtension(item.Path), StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList(),
            "modifiedTime" => _config.Items
                .OrderByDescending(GetLastWriteTimeUtc)
                .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList(),
            _ => _config.Items
                .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList()
        };

        _config.Items.Clear();
        Items.Clear();

        foreach (var item in sorted)
        {
            _config.Items.Add(item);
            Items.Add(item);
        }
    }

    private static DateTime GetLastWriteTimeUtc(FenceItemConfig item)
    {
        if (File.Exists(item.Path) || Directory.Exists(item.Path))
        {
            return File.GetLastWriteTimeUtc(item.Path);
        }

        return DateTime.MinValue;
    }

    private void NormalizeDisplayNames()
    {
        foreach (var item in _config.Items)
        {
            var displayName = DesktopItemNames.FromPath(item.Path);
            if (!string.Equals(item.DisplayName, displayName, StringComparison.Ordinal))
            {
                item.DisplayName = displayName;
            }
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
