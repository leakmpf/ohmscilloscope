using System.Collections.ObjectModel;
using System.ComponentModel;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// Central ViewModel for the oscilloscope UI.
/// Owns the three model concerns and exposes bindable properties.
/// Raises <see cref="DisplayInvalidated"/> whenever the GraphicsView needs a redraw.
/// </summary>
public class OscilloscopeViewModel : INotifyPropertyChanged
{
    public const int ChannelCount = 4;

    private static readonly string[] ChannelColorKeys =
        Enumerable.Range(0, ChannelCount).Select(i => $"OscChannel{i}").ToArray();

    // Models
    public ChannelData Data { get; } = new(ChannelCount);
    public DeviceSettings Device { get; } = new();
    public DisplaySettings Display { get; } = new(ChannelCount);

    // UI collections
    public ObservableCollection<ChannelInfo> Channels { get; } = [];

    // Bindable properties
    private float _timebaseX = 1f;
    public float TimebaseX
    {
        get => _timebaseX;
        set { _timebaseX = value; Display.TimebaseX = value; OnPropertyChanged(nameof(TimebaseX)); OnPropertyChanged(nameof(TimebaseXText)); Invalidate(); }
    }
    public string TimebaseXText => $"{TimebaseX:F1}x";

    private float _timebaseY = 1f;
    public float TimebaseY
    {
        get => _timebaseY;
        set { _timebaseY = value; Display.TimebaseY = value; OnPropertyChanged(nameof(TimebaseY)); OnPropertyChanged(nameof(TimebaseYText)); Invalidate(); }
    }
    public string TimebaseYText => $"{TimebaseY:F1}x";

    private int _triggerChannel;
    public int TriggerChannel
    {
        get => _triggerChannel;
        set { _triggerChannel = value; Device.TriggerChannel = value; OnPropertyChanged(nameof(TriggerChannel)); Invalidate(); }
    }

    private string _triggerValueText = "0";
    public string TriggerValueText
    {
        get => _triggerValueText;
        set
        {
            _triggerValueText = value;
            if (float.TryParse(value, out float v))
            {
                Device.TriggerValue = v;
                Invalidate();
            }
            OnPropertyChanged(nameof(TriggerValueText));
        }
    }

    private CouplingMode _coupling = CouplingMode.DC;
    public CouplingMode Coupling
    {
        get => _coupling;
        set { _coupling = value; Device.Coupling = value; OnPropertyChanged(nameof(Coupling)); Invalidate(); }
    }

    // Events 

    /// <summary>Raised when the display needs a redraw.</summary>
    public event Action? DisplayInvalidated;

    public event PropertyChangedEventHandler? PropertyChanged;

    // Constructor

    public OscilloscopeViewModel()
    {
        for (int i = 0; i < ChannelCount; i++)
            Channels.Add(new ChannelInfo(i, AppRes.Color(ChannelColorKeys[i])));
    }

    // Public API

    /// <summary>
    /// Loads sample data for all channels. Called from data source (WiFi / demo).
    /// </summary>
    public void LoadFrame(params float[][] channelData)
    {
        for (int i = 0; i < Math.Min(channelData.Length, ChannelCount); i++)
            Data[i] = channelData[i];

        Invalidate();
    }

    public void ToggleChannel(ChannelInfo channel)
    {
        channel.IsVisible = !channel.IsVisible;
        Display.ChannelVisible[channel.Index] = channel.IsVisible;
        Invalidate();
    }

    public void LoadDemoData()
    {
        var frame = ReceivedFrame.LoadEmbeddedDummy();
        Data.LoadFrom(frame);
        Invalidate();
    }

    /// <summary>Color resource keys for the drawable to look up.</summary>
    public string[] GetChannelColorKeys() => ChannelColorKeys;

    // Private helpers

    private void Invalidate() => DisplayInvalidated?.Invoke();

    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
