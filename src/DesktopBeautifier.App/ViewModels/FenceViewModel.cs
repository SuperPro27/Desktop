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
    private bool _useNativeMembers;
    private IReadOnlyList<FenceBounds> _nativeMemberHoles = [];
    private string? _memberViewWarning;

    public FenceViewModel(FenceConfig config)
    {
        _config = config;
        _canvasX = config.X;
        _canvasY = config.Y;
        _width = config.Width;
        _height = config.Height;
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

    public int IconPixels => ViewMode switch
    {
        "compact" => 32,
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
        _ => IconSize switch
        {
            "small" => 32,
            "large" => 64,
            _ => 48
        }
    };

    public double ItemWidth => ViewMode switch
    {
        "compact" => 64,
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
        _ => IconSize switch
        {
            "small" => 72,
            "large" => 108,
            _ => 86
        }
    };

    public double ItemMinHeight => ViewMode switch
    {
        "compact" => 58,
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
        _ => 76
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

    public bool UseNativeMembers
    {
        get => _useNativeMembers;
        set
        {
            if (_useNativeMembers == value) return;
            _useNativeMembers = value;
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<FenceBounds> NativeMemberHoles
    {
        get => _nativeMemberHoles;
        set
        {
            _nativeMemberHoles = value;
            OnPropertyChanged();
        }
    }

    public string? MemberViewWarning
    {
        get => _memberViewWarning;
        set
        {
            if (_memberViewWarning == value) return;
            _memberViewWarning = value;
            OnPropertyChanged();
        }
    }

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

    public void AddItem(string path)
    {
        if (Items.Any(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var item = new FenceItemConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = Directory.Exists(path) ? "folder" : "file",
            Path = path,
            DisplayName = DesktopItemNames.FromPath(path),
            ManualOrder = _config.Items.Count == 0 ? 0 : _config.Items.Max(candidate => candidate.ManualOrder) + 1
        };

        _config.Items.Add(item);
        Items.Add(item);

        if (SortMode != "manual")
        {
            ApplySort();
        }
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
        for (var index = 0; index < _config.Items.Count; index++)
        {
            _config.Items[index].ManualOrder = index;
        }
        Items.Clear();
        foreach (var configItem in _config.Items)
        {
            Items.Add(configItem);
        }

        return true;
    }

    private void ApplySort()
    {
        var sorted = FenceMemberLayoutEngine.OrderItems(_config).ToList();
        Items.Clear();

        foreach (var item in sorted)
        {
            Items.Add(item);
        }
    }

    public void AddExistingItem(FenceItemConfig item)
    {
        if (_config.Items.Any(candidate => candidate.Id == item.Id || string.Equals(
            NativeDesktopFenceLayoutService.ResolveIdentity(candidate),
            NativeDesktopFenceLayoutService.ResolveIdentity(item),
            StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        item.ManualOrder = _config.Items.Count == 0
            ? 0
            : _config.Items.Max(candidate => candidate.ManualOrder) + 1;
        _config.Items.Add(item);
        Items.Add(item);
        if (SortMode != "manual") ApplySort();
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
