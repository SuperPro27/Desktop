using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.ViewModels;

public sealed class FenceViewModel : INotifyPropertyChanged
{
    private readonly FenceConfig _config;

    public FenceViewModel(FenceConfig config)
    {
        _config = config;
        Items = new ObservableCollection<FenceItemConfig>(_config.Items);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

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

    public ObservableCollection<FenceItemConfig> Items { get; }

    public void ToggleCollapsed()
    {
        Collapsed = !Collapsed;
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
            DisplayName = Path.GetFileName(path)
        };

        _config.Items.Add(item);
        Items.Add(item);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
