using System.ComponentModel;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// UI representation of a single oscilloscope channel.
/// Bridges the display color (from resources) with the visibility toggle.
/// </summary>
public class ChannelInfo : INotifyPropertyChanged
{
    private bool _isVisible = true;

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

    public ChannelInfo(int index, Color color)
    {
        Index = index;
        DisplayNumber = (index + 1).ToString();
        DisplayColor = color;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
