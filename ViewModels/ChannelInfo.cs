using System.ComponentModel;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// UI representation of a single oscilloscope channel.
/// Bridges the display color (from resources) with the visibility toggle and position offset.
/// </summary>
public class ChannelInfo : INotifyPropertyChanged
{
    private bool _isVisible = true;
    private float _positionOffset;

    public int Index { get; }
    public string DisplayNumber { get; }
    public Color DisplayColor { get; }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value) return;
            _isVisible = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
        }
    }

    public float PositionOffset
    {
        get => _positionOffset;
        set
        {
            if (Math.Abs(_positionOffset - value) < 0.01f) return;
            _positionOffset = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PositionOffset)));
        }
    }

    public ChannelInfo(int index, Color color)
    {
        Index = index;
        DisplayNumber = (index + 1).ToString();
        DisplayColor = color;
        _positionOffset = 0f;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
