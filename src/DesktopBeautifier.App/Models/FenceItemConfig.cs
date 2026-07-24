using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace DesktopBeautifier.Models;

public sealed class FenceItemConfig : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _path = string.Empty;
    private string _displayName = string.Empty;
    private string? _coverImagePath;
    private double _canvasX = 28;
    private double _canvasY = 28;
    private ImageSource? _iconSource;
    private ShellItemIdentity _shellIdentity = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = "file";
    public ShellItemIdentity ShellIdentity
    {
        get => _shellIdentity;
        set
        {
            value ??= new ShellItemIdentity();
            if (ReferenceEquals(_shellIdentity, value))
            {
                return;
            }

            _shellIdentity = value;
            OnPropertyChanged();
        }
    }

    [JsonIgnore]
    public string MonitorId { get; set; } = "primary";
    [JsonIgnore]
    public double X { get; set; } = 28;
    [JsonIgnore]
    public double Y { get; set; } = 28;
    [JsonIgnore]
    public double Width { get; set; } = 86;
    [JsonIgnore]
    public double Height { get; set; } = 78;
    public string Path
    {
        get => _path;
        set
        {
            if (_path == value)
            {
                return;
            }

            _path = value;
            OnPropertyChanged();
        }
    }

    [JsonIgnore]
    public double CanvasX
    {
        get => _canvasX;
        set
        {
            if (Math.Abs(_canvasX - value) < 0.1)
            {
                return;
            }

            _canvasX = value;
            OnPropertyChanged();
        }
    }

    [JsonIgnore]
    public double CanvasY
    {
        get => _canvasY;
        set
        {
            if (Math.Abs(_canvasY - value) < 0.1)
            {
                return;
            }

            _canvasY = value;
            OnPropertyChanged();
        }
    }
    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (_displayName == value)
            {
                return;
            }

            _displayName = value;
            OnPropertyChanged();
        }
    }

    public string? CoverImagePath
    {
        get => _coverImagePath;
        set
        {
            if (_coverImagePath == value)
            {
                return;
            }

            _coverImagePath = value;
            OnPropertyChanged();
        }
    }

    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;
            OnPropertyChanged();
        }
    }

    [JsonIgnore]
    public ImageSource? IconSource
    {
        get => _iconSource;
        set
        {
            if (ReferenceEquals(_iconSource, value))
            {
                return;
            }

            _iconSource = value;
            OnPropertyChanged();
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
