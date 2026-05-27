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
    public const int ChannelCount = 2;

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
    public ICommand SetTriggerEdgeCommand { get; }
    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand CycleTriggerChannelCommand { get; }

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
    private float triggerLevel;

    [ObservableProperty]
    private CouplingMode coupling = CouplingMode.DC;

    [ObservableProperty]
    private TriggerEdgeMode triggerEdgeMode = TriggerEdgeMode.Rising;

    [ObservableProperty]
    private int oscilloscopePort = 12345;

    [ObservableProperty]
    private bool isDataLive;

    [ObservableProperty]

    private bool _isAutoConnecting = false;

    public string TriggerLevelText
    {
        get => TriggerLevel.ToString("F2");
        set
        {
            if (float.TryParse(value, out var parsed))
                TriggerLevel = parsed;
        }
    }
    public ChannelInfo SelectedTriggerChannel
    {
        get
        {
            if (Channels.Count == 0)
                throw new InvalidOperationException("No channels available.");

            int safeIndex = Math.Clamp(TriggerChannel, 0, Channels.Count - 1);

            return Channels[safeIndex];
        }
    }

    // Helper properties for button backgrounds so view can bind to them
    public Color AcButtonBackground => Coupling == CouplingMode.AC ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color DcButtonBackground => Coupling == CouplingMode.DC ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    public Color RisingEdgeButtonBackground => TriggerEdgeMode == TriggerEdgeMode.Rising ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color FallingEdgeButtonBackground => TriggerEdgeMode == TriggerEdgeMode.Falling ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    // Trigger engine properties
    [ObservableProperty]
    private bool isTriggered;

    [ObservableProperty]
    private int framesSinceLastTrigger;

    // Events 
    /// <summary>Raised when the display needs a redraw.</summary>
    public event Action? DisplayInvalidated;

    private OscilloscopeUdpService? _udpService;
    private TriggerEngine? _triggerEngine;


    // Constructor
    public OscilloscopeViewModel()
    {
        for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
            Channels.Add(new ChannelInfo(channelIndex, AppRes.Color(ChannelColorKeys[channelIndex])));

        TriggerChannel = 0;

        // Subscribe to channel property changes (visibility and offset)
        foreach (var channel in Channels)
        {
            channel.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == nameof(ChannelInfo.IsVisible))
                {
                    Display.ChannelVisible[channel.Index] = channel.IsVisible;
                    Invalidate();
                }
                else if (args.PropertyName == nameof(ChannelInfo.PositionOffset))
                {
                    Display.ChannelOffset[channel.Index] = channel.PositionOffset;
                    Invalidate();
                }
            };
        }

        // Commands
        ToggleChannelCommand = new RelayCommand<ChannelInfo>(channel => { if (channel is not null) ToggleChannel(channel); });
        SetCouplingCommand = new RelayCommand<string>(couplingModeString =>
        {
            if (Enum.TryParse<CouplingMode>(couplingModeString ?? "DC", true, out var couplingMode))
                Coupling = couplingMode;
        });
        SetTriggerEdgeCommand = new RelayCommand<string>(triggerEdgeModeString =>
        {
            if (Enum.TryParse<TriggerEdgeMode>(triggerEdgeModeString ?? "Rising", true, out var triggerEdgeMode))
                TriggerEdgeMode = triggerEdgeMode;
        });
        ConnectCommand = new RelayCommand(async () => await ToggleConnectionAsync());
        DisconnectCommand = new RelayCommand(async () => await ToggleConnectionAsync());
        CycleTriggerChannelCommand =new RelayCommand(CycleTriggerChannel);
        // Load saved preferences
        OscilloscopePort = Preferences.Get("oscilloscope_port", 12345);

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

                OnPropertyChanged(nameof(SelectedTriggerChannel));

                if (_triggerEngine != null)
                    _triggerEngine.Reset();

                IsTriggered = false;

                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(TriggerLevel))
            {
                Device.TriggerValue = TriggerLevel;

                OnPropertyChanged(nameof(TriggerLevelText));

                if (_triggerEngine != null)
                    _triggerEngine.Reset();

                IsTriggered = false;
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(Coupling))
            {
                Device.Coupling = Coupling;
                OnPropertyChanged(nameof(AcButtonBackground));
                OnPropertyChanged(nameof(DcButtonBackground));
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(TriggerEdgeMode))
            {
                Device.TriggerEdgeMode = TriggerEdgeMode;
                OnPropertyChanged(nameof(RisingEdgeButtonBackground));
                OnPropertyChanged(nameof(FallingEdgeButtonBackground));

                // Reset trigger when edge mode changes
                if (_triggerEngine != null)
                    _triggerEngine.Reset();
                IsTriggered = false;
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(OscilloscopePort))
            {
                // Auto-connect when port changes
                _ = AutoConnectAsync();
            }
        };
    }

    // Public API

    /// <summary>
    /// Auto-connects when port changes. Prevents multiple simultaneous connection attempts.
    /// </summary>
    private async Task AutoConnectAsync()
    {
        if (_isAutoConnecting)
            return;

        _isAutoConnecting = true;

        try
        {
            // Disconnect first if already connected
            if (IsDataLive)
                await DisconnectAsync();

            await ConnectAsync();
        }
        catch (Exception ex)
        {
        }
        finally
        {
            _isAutoConnecting = false;
        }
    }

    /// <summary>
    /// Toggles the connection to the oscilloscope device.
    /// If disconnected, attempts to connect. If connected, disconnects.
    /// </summary>
    public async Task ToggleConnectionAsync()
    {
        if (IsDataLive)
        {
            await DisconnectAsync();
        }
        else
        {
            await ConnectAsync();
        }
    }

    /// <summary>
    /// Initiates a UDP connection to the oscilloscope device.
    /// </summary>
    private async Task ConnectAsync()
    {
        try
        {
            await ConnectToOscilloscopeInternalAsync(OscilloscopePort);
            IsDataLive = false;

            // Save to preferences for next launch
            Preferences.Set("oscilloscope_port", OscilloscopePort);
        }
        catch (Exception exception)
        {
            await ErrorLogger.LogErrorAsync($"Connection failed: {exception.Message}", exception);
            IsDataLive = false;
        }
    }

    /// <summary>
    /// Disconnects from the oscilloscope device.
    /// </summary>
    private async Task DisconnectAsync()
    {
        try
        {
            if (_triggerEngine != null)
            {
                _triggerEngine.Reset();
                _triggerEngine = null;
            }

            if (_udpService != null)
            {
                _udpService.Stop();
                _udpService.Dispose();
                _udpService = null;
            }

            IsDataLive = false;
            IsTriggered = false;
            FramesSinceLastTrigger = 0;
        }
        catch (Exception exception)
        {
            await ErrorLogger.LogErrorAsync($"Disconnect error: {exception.Message}", exception);
        }
    }

    /// <summary>
    /// Internal: Initiates UDP connection with event subscriptions.
    /// </summary>
    private async Task ConnectToOscilloscopeInternalAsync(int port)
    {
        try
        {
            // Initialize trigger engine
            _triggerEngine = new TriggerEngine();
            _triggerEngine.TriggeredFrameReady += frame => MainThread.BeginInvokeOnMainThread(() =>
            {
                IsTriggered = _triggerEngine.IsTriggered;
                FramesSinceLastTrigger = _triggerEngine.FramesSinceLastTrigger;
                LoadFrame(frame);
            });

            _udpService = new OscilloscopeUdpService();

            // Subscribe to frame events - feed them to trigger engine
            _udpService.FrameReceived += frame => MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_triggerEngine != null)
                {
                    _triggerEngine.ProcessFrame(frame, Device);
                }
            });

            // Subscribe to data live status changes
            _udpService.DataLiveStatusChanged += isLive => MainThread.BeginInvokeOnMainThread(() =>
            {
                IsDataLive = isLive;

                // Reset trigger engine when data is not live
                if (!isLive && _triggerEngine != null)
                {
                    _triggerEngine.Reset();
                    IsTriggered = false;
                    FramesSinceLastTrigger = 0;
                }
            });

            _udpService.ConnectionError += errorMessage => MainThread.BeginInvokeOnMainThread(async () =>
            {
                await ErrorLogger.LogErrorAsync(errorMessage);
                IsDataLive = false;
                if (_triggerEngine != null)
                {
                    _triggerEngine.Reset();
                }
            });

            _udpService.Start(port);
        }
        catch (Exception exception)
        {
            await ErrorLogger.LogErrorAsync($"Failed to connect: {exception.Message}", exception);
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

    private void CycleTriggerChannel()
    {
        if (Channels.Count == 0)
            return;

        TriggerChannel = (TriggerChannel + 1) % Channels.Count;

        OnPropertyChanged(nameof(SelectedTriggerChannel));
    }
}
