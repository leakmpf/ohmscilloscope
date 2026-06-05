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
    public ICommand CycleAcquisitionModeCommand { get; }
    public ICommand ReconfigCommand { get; }
    public ICommand IncreasePoti1Command { get; }
    public ICommand DecreasePoti1Command { get; }
    public ICommand IncreasePoti2Command { get; }
    public ICommand DecreasePoti2Command { get; }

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

    // Button text: shows the active sub-mode (50 Ω or plain)
    public string AcButtonText => Coupling == CouplingMode.AC_50 ? "AC 50Ω" : "AC";
    public string DcButtonText => Coupling == CouplingMode.DC_50 ? "DC 50Ω" : "DC";

    // Button backgrounds: highlight the whole family (AC or DC), not just one variant
    public Color AcButtonBackground => Coupling is CouplingMode.AC or CouplingMode.AC_50
        ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color DcButtonBackground => Coupling is CouplingMode.DC or CouplingMode.DC_50
        ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    public Color RisingEdgeButtonBackground => TriggerEdgeMode == TriggerEdgeMode.Rising ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color FallingEdgeButtonBackground => TriggerEdgeMode == TriggerEdgeMode.Falling ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    public Color ReconfigButtonBackground => AppRes.Color("Accent");

    public Color IncreasePoti1ButtonBackground => Poti1Index < 9 ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color DecreasePoti1ButtonBackground => Poti1Index > 0 ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color IncreasePoti2ButtonBackground => Poti2Index < 9 ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color DecreasePoti2ButtonBackground => Poti2Index > 0 ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    public string AcquisitionModeText => AcquisitionMode switch
    {
        AcquisitionMode.Run    => "RUN",
        AcquisitionMode.Single => "SINGLE",
        _                      => "STOP"
    };

    public Color AcquisitionModeBackground => AcquisitionMode switch
    {
        AcquisitionMode.Run    => AppRes.Color("OscRunMode"),
        AcquisitionMode.Single => AppRes.Color("OscSingleMode"),
        _                      => AppRes.Color("OscControlBg")
    };

    // 10 evenly spaced steps across the 0–1023 potentiometer range
    private static readonly ushort[] PotiSteps =
        Enumerable.Range(0, 10).Select(i => (ushort)Math.Round(i * 1023.0 / 9)).ToArray();

    public string Poti1Text => PotiSteps[Poti1Index].ToString();
    public string Poti2Text => PotiSteps[Poti2Index].ToString();

    // Trigger engine properties
    [ObservableProperty]
    private AcquisitionMode acquisitionMode = AcquisitionMode.Stop;

    [ObservableProperty]
    private bool isReconfigDone = false;

    [ObservableProperty]
    private int poti1Index = 0;

    [ObservableProperty]
    private int poti2Index = 0;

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
        SetCouplingCommand = new RelayCommand<string>(group =>
        {
            Coupling = group switch
            {
                // Tap DC family: if already on DC toggle to DC_50, and vice-versa;
                //                coming from AC always lands on plain DC first.
                "DC" => Coupling == CouplingMode.DC ? CouplingMode.DC_50 : CouplingMode.DC,
                // Tap AC family: same symmetrical logic.
                "AC" => Coupling == CouplingMode.AC ? CouplingMode.AC_50 : CouplingMode.AC,
                _    => Coupling
            };
        });
        SetTriggerEdgeCommand = new RelayCommand<string>(triggerEdgeModeString =>
        {
            if (Enum.TryParse<TriggerEdgeMode>(triggerEdgeModeString ?? "Rising", true, out var triggerEdgeMode))
                TriggerEdgeMode = triggerEdgeMode;
        });
        ConnectCommand = new RelayCommand(async () => await ToggleConnectionAsync());
        DisconnectCommand = new RelayCommand(async () => await ToggleConnectionAsync());
        CycleTriggerChannelCommand = new RelayCommand(CycleTriggerChannel);
        CycleAcquisitionModeCommand = new RelayCommand(CycleAcquisitionMode);
        ReconfigCommand = new RelayCommand(async () => await ExecuteReconfigAsync());
        IncreasePoti1Command = new RelayCommand(() => { if (Poti1Index < 9) Poti1Index++; });
        DecreasePoti1Command = new RelayCommand(() => { if (Poti1Index > 0) Poti1Index--; });
        IncreasePoti2Command = new RelayCommand(() => { if (Poti2Index < 9) Poti2Index++; });
        DecreasePoti2Command = new RelayCommand(() => { if (Poti2Index > 0) Poti2Index--; });
        // Load saved preferences
        OscilloscopePort = Preferences.Get("oscilloscope_port", 12345);

        // Kick off the initial connection now that all subscriptions are in place.
        // The OscilloscopePort assignment above happens before this handler is wired,
        // so the PropertyChanged-triggered path never fires on startup.
        _ = AutoConnectAsync();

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
                OnPropertyChanged(nameof(AcButtonText));
                OnPropertyChanged(nameof(DcButtonText));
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
            else if (eventArgs.PropertyName == nameof(AcquisitionMode))
            {
                OnPropertyChanged(nameof(AcquisitionModeText));
                OnPropertyChanged(nameof(AcquisitionModeBackground));
            }
            else if (eventArgs.PropertyName == nameof(Poti1Index))
            {
                OnPropertyChanged(nameof(Poti1Text));
                OnPropertyChanged(nameof(IncreasePoti1ButtonBackground));
                OnPropertyChanged(nameof(DecreasePoti1ButtonBackground));
            }
            else if (eventArgs.PropertyName == nameof(Poti2Index))
            {
                OnPropertyChanged(nameof(Poti2Text));
                OnPropertyChanged(nameof(IncreasePoti2ButtonBackground));
                OnPropertyChanged(nameof(DecreasePoti2ButtonBackground));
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
                if (AcquisitionMode == AcquisitionMode.Single)
                    AcquisitionMode = AcquisitionMode.Stop;
            });

            _udpService = new OscilloscopeUdpService();

            // Subscribe to frame events - gate by acquisition mode before feeding trigger engine
            _udpService.FrameReceived += frame => MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_triggerEngine == null || AcquisitionMode == AcquisitionMode.Stop)
                    return;
                _triggerEngine.ProcessFrame(frame, Device);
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

    private void CycleAcquisitionMode()
    {
        AcquisitionMode = AcquisitionMode switch
        {
            AcquisitionMode.Stop   => AcquisitionMode.Run,
            AcquisitionMode.Run    => AcquisitionMode.Single,
            AcquisitionMode.Single => AcquisitionMode.Stop,
            _                      => AcquisitionMode.Stop
        };
    }

    private async Task ExecuteReconfigAsync()
    {
        if (_udpService != null)
        {
            await _udpService.SendConfigAndWaitAckAsync(
                PotiSteps[Poti1Index],
                PotiSteps[Poti2Index],
                Coupling);
        }
        // Mark reconfig done regardless of whether the ACK arrived —
        // the config packet was sent either way.
        IsReconfigDone = true;
    }
}
