using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DesktopBeautifier.Services;

public sealed class FenceDragVisualState : INotifyPropertyChanged
{
    private bool _isDropTargetHighlighted;
    private bool _isSnapHighlighted;
    private string? _insertionBeforeItemId;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsDropTargetHighlighted
    {
        get => _isDropTargetHighlighted;
        set
        {
            if (_isDropTargetHighlighted == value)
            {
                return;
            }

            _isDropTargetHighlighted = value;
            OnPropertyChanged();
        }
    }

    public bool IsSnapHighlighted
    {
        get => _isSnapHighlighted;
        set
        {
            if (_isSnapHighlighted == value)
            {
                return;
            }

            _isSnapHighlighted = value;
            OnPropertyChanged();
        }
    }

    public string? InsertionBeforeItemId
    {
        get => _insertionBeforeItemId;
        set
        {
            if (_insertionBeforeItemId == value)
            {
                return;
            }

            _insertionBeforeItemId = value;
            OnPropertyChanged();
        }
    }

    public void Clear()
    {
        IsDropTargetHighlighted = false;
        IsSnapHighlighted = false;
        InsertionBeforeItemId = null;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
