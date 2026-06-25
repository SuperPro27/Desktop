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

    public FenceViewModel(FenceConfig config)
    {
        _config = config;
        NormalizeDisplayNames();
        Items = new ObservableCollection<FenceItemConfig>(_config.Items);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id => _config.Id;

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

    public double Width
    {
        get => _config.Width;
        set
        {
            if (Math.Abs(_config.Width - value) < 0.1) return;
            _config.Width = Math.Max(220, value);
            OnPropertyChanged();
        }
    }

    public double Height
    {
        get => _config.Height;
        set
        {
            if (Math.Abs(_config.Height - value) < 0.1) return;
            _config.Height = Math.Max(120, value);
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
        }
    }

    public int IconPixels => IconSize switch
    {
        "small" => 32,
        "large" => 64,
        _ => 48
    };

    public double ItemWidth => IconSize switch
    {
        "small" => 72,
        "large" => 108,
        _ => 86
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
            DisplayName = DesktopItemNames.FromPath(path)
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
