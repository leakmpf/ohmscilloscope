using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// Central ViewModel for the oscilloscope UI.
/// Owns the three model concerns and exposes bindable properties.
/// Raises <see cref="DisplayInvalidated"/> whenever the GraphicsView needs a redraw.
/// </summary>
public partial class OscilloscopeViewModel : ObservableObject
{
    public const int ChannelCount = 4;

    private static readonly string[] ChannelColorKeys =
        Enumerable.Range(0, ChannelCount).Select(channelIndex => $"OscChannel{channelIndex}").ToArray();

    // Models
    public ChannelData Data { get; } = new(ChannelCount);
    public DeviceSettings Device { get; } = new();
    public DisplaySettings Display { get; } = new(ChannelCount);

    // UI collections
    public ObservableCollection<ChannelInfo> Channels { get; } = [];

    // Commands
    public ICommand ToggleChannelCommand { get; }
    public ICommand SetCouplingCommand { get; }
    public ICommand LoadDemoCommand { get; }

    // Bindable properties
    [ObservableProperty]
    private float timebaseX = 1f;

    public string TimebaseXText => $"{TimebaseX:F1}x";

    [ObservableProperty]
    private float voltageScale = 1f;

    public string VoltageScaleText => $"{VoltageScale:F1}x";

    [ObservableProperty]
    private int triggerChannel;

    [ObservableProperty]
    private string triggerLevelText = "0";

    [ObservableProperty]
    private CouplingMode coupling = CouplingMode.DC;

    // Helper properties for button backgrounds so view can bind to them
    public Color AcButtonBackground => Coupling == CouplingMode.AC ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color DcButtonBackground => Coupling == CouplingMode.DC ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    // Events 

    /// <summary>Raised when the display needs a redraw.</summary>
    public event Action? DisplayInvalidated;

    // Constructor

    public OscilloscopeViewModel()
    {
        for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
            Channels.Add(new ChannelInfo(channelIndex, AppRes.Color(ChannelColorKeys[channelIndex])));

        // Commands
        ToggleChannelCommand = new RelayCommand<ChannelInfo>(channel => { if (channel is not null) ToggleChannel(channel); });
        SetCouplingCommand = new RelayCommand<string>(couplingModeString =>
        {
            if (Enum.TryParse<CouplingMode>(couplingModeString ?? "DC", true, out var couplingMode))
                Coupling = couplingMode;
        });
        LoadDemoCommand = new RelayCommand(() => LoadDemoData());

        // Subscribe to property changes
        PropertyChanged += (sender, eventArgs) =>
        {
            if (eventArgs.PropertyName == nameof(TimebaseX))
            {
                Display.TimebaseX = TimebaseX;
                OnPropertyChanged(nameof(TimebaseXText));
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(VoltageScale))
            {
                Display.TimebaseY = VoltageScale;
                OnPropertyChanged(nameof(VoltageScaleText));
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(TriggerChannel))
            {
                Device.TriggerChannel = TriggerChannel;
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(TriggerLevelText))
            {
                if (float.TryParse(TriggerLevelText, out float triggerValue))
                {
                    Device.TriggerValue = triggerValue;
                    Invalidate();
                }
            }
            else if (eventArgs.PropertyName == nameof(Coupling))
            {
                Device.Coupling = Coupling;
                OnPropertyChanged(nameof(AcButtonBackground));
                OnPropertyChanged(nameof(DcButtonBackground));
                Invalidate();
            }
        };
    }

    // Public API

    /// <summary>
    /// Loads sample data for all channels. Called from data source (WiFi / demo).
    /// </summary>
    public void LoadFrame(params float[][] channelData)
    {
        for (int channelIndex = 0; channelIndex < Math.Min(channelData.Length, ChannelCount); channelIndex++)
            Data[channelIndex] = channelData[channelIndex];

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
}
