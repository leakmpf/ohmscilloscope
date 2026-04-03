using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;
using ohmscilloscope.Services;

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
    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand ToggleSettingsCommand { get; }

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

    [ObservableProperty]
    private string oscilloscopeIpAddress = "192.168.1.100";

    [ObservableProperty]
    private int oscilloscopePort = 5000;

    [ObservableProperty]
    private bool isConnected;

    [ObservableProperty]
    private string connectionStatus = "Disconnected";

    // Helper properties for button backgrounds so view can bind to them
    public Color AcButtonBackground => Coupling == CouplingMode.AC ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color DcButtonBackground => Coupling == CouplingMode.DC ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    // Events 
    /// <summary>Raised when the display needs a redraw.</summary>
    public event Action? DisplayInvalidated;

    private OscilloscopeTcpService? _tcpService;

    [ObservableProperty]
    private bool _isSettingsVisible;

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
        ConnectCommand = new RelayCommand(async () => await ConnectAsync());
        DisconnectCommand = new RelayCommand(async () => await DisconnectAsync());
        ToggleSettingsCommand = new RelayCommand(ToggleSettings);

        // Load saved preferences
        OscilloscopeIpAddress = Preferences.Get("oscilloscope_ip", "192.168.1.100");
        OscilloscopePort = Preferences.Get("oscilloscope_port", 5000);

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
    /// Initiates a TCP connection to the oscilloscope device.
    /// </summary>
    public async Task ConnectAsync()
    {
        try
        {
            ConnectionStatus = "Connecting...";
            await ConnectToOscilloscopeInternalAsync(OscilloscopeIpAddress, OscilloscopePort);
            IsConnected = true;
            ConnectionStatus = $"Connected to {OscilloscopeIpAddress}:{OscilloscopePort}";

            // Save to preferences for next launch
            Preferences.Set("oscilloscope_ip", OscilloscopeIpAddress);
            Preferences.Set("oscilloscope_port", OscilloscopePort);
        }
        catch (Exception exception)
        {
            IsConnected = false;
            ConnectionStatus = $"Connection failed: {exception.Message}";
            System.Diagnostics.Debug.WriteLine($"Connection error: {exception}");
        }
    }

    /// <summary>
    /// Disconnects from the oscilloscope device.
    /// </summary>
    public async Task DisconnectAsync()
    {
        try
        {
            if (_tcpService != null)
            {
                await _tcpService.DisconnectAsync();
                _tcpService = null;
            }
            IsConnected = false;
            ConnectionStatus = "Disconnected";
        }
        catch (Exception exception)
        {
            ConnectionStatus = $"Disconnect error: {exception.Message}";
            System.Diagnostics.Debug.WriteLine($"Disconnect error: {exception}");
        }
    }

    /// <summary>
    /// Internal: Initiates TCP connection with event subscriptions.
    /// </summary>
    private async Task ConnectToOscilloscopeInternalAsync(string ipAddress, int port)
    {
        try
        {
            _tcpService = new OscilloscopeTcpService();

            // Subscribe to frame events
            _tcpService.FrameReceived += frame => MainThread.BeginInvokeOnMainThread(() =>
            {
                LoadFrame(frame);
            });

            _tcpService.ConnectionError += errorMessage => MainThread.BeginInvokeOnMainThread(() =>
            {
                ConnectionStatus = $"TCP Error: {errorMessage}";
                IsConnected = false;
                System.Diagnostics.Debug.WriteLine($"TCP Error: {errorMessage}");
            });

            await _tcpService.ConnectAsync(ipAddress, port);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to connect: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Loads frame data including sample rate information.
    /// </summary>
    public void LoadFrame(ReceivedFrame frame)
    {
        Data.LoadFrom(frame);
        Invalidate();
    }

    /// <summary>
    /// Toggles the visibility of a channel.
    /// </summary>
    public void ToggleChannel(ChannelInfo channel)
    {
        channel.IsVisible = !channel.IsVisible;
        Display.ChannelVisible[channel.Index] = channel.IsVisible;
        Invalidate();
    }

    /// <summary>Color resource keys for the drawable to look up.</summary>
    public string[] GetChannelColorKeys() => ChannelColorKeys;

    // Private helpers

    private void Invalidate() => DisplayInvalidated?.Invoke();

    private void ToggleSettings()
    {
        _isSettingsVisible = !_isSettingsVisible;
        base.OnPropertyChanged(nameof(IsSettingsVisible));
    }
}
