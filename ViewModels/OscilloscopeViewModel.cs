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

    // Time/Div discrete step values (seconds per division)
    public static readonly float[] TimeDivSteps =
    [
        1e-6f, 1e-5f, 1e-4f, 2e-4f, 5e-4f,     // 1µs, 10µs, 100µs, 200µs, 500µs
        1e-3f, 1e-2f, 0.1f,  0.2f,  0.5f, 1.0f  // 1ms, 10ms, 100ms, 200ms, 500ms, 1s
    ];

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
    public ICommand IncreaseTimeDivCommand { get; }
    public ICommand DecreaseTimeDivCommand { get; }
    public ICommand ShowTimeDivEntryCommand { get; }
    public ICommand CommitTimeDivEntryCommand { get; }

    // Bindable properties

    [ObservableProperty]
    private float triggerHorizPosition = 0.5f; // 0.0 = left, 0.5 = center, 1.0 = right

    public string TriggerHorizPositionText =>
        $"{(int)MathF.Round(TriggerHorizPosition * 100)}%";

    [ObservableProperty]
    private float timeDivSeconds = 1e-3f; // source of truth: 1µs–1s

    // Log-scale gateway for the XAML Slider (Minimum=-6, Maximum=0 → 1µs–1s).
    // Not [ObservableProperty] — notified manually from the TimeDivSeconds handler.
    public float TimeDivSliderLogValue
    {
        get => MathF.Log10(Math.Max(TimeDivSeconds, 1e-6f));
        set => TimeDivSeconds = Math.Clamp(MathF.Pow(10f, value), 1e-6f, 1.0f);
    }

    [ObservableProperty]
    private bool isTimeDivEntryVisible = false;

    [ObservableProperty]
    private string timeDivEntryText = "";

    [ObservableProperty]
    private AcquisitionDisplayState acquisitionDisplayState = AcquisitionDisplayState.NoData;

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

    // Computed Time/Div label for any continuous value (e.g. "250µs/div", "10ms/div")
    public string TimeDivText => FormatTimeDivLabel(TimeDivSeconds);

    public Color IncreaseTimeDivButtonBackground =>
        TimeDivSeconds < TimeDivSteps[^1] - 1e-9f ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    public Color DecreaseTimeDivButtonBackground =>
        TimeDivSeconds > TimeDivSteps[0] + 1e-9f ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    // Coupling buttons
    public string AcButtonText => Coupling == CouplingMode.AC_50 ? "AC 50Ω" : "AC";
    public string DcButtonText => Coupling == CouplingMode.DC_50 ? "DC 50Ω" : "DC";
    public Color AcButtonBackground => Coupling is CouplingMode.AC or CouplingMode.AC_50
        ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color DcButtonBackground => Coupling is CouplingMode.DC or CouplingMode.DC_50
        ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    public Color RisingEdgeButtonBackground  => TriggerEdgeMode == TriggerEdgeMode.Rising  ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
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

    private static readonly ushort[] PotiSteps =
        Enumerable.Range(0, 10).Select(i => (ushort)Math.Round(i * 1023.0 / 9)).ToArray();

    public string Poti1Text => PotiSteps[Poti1Index].ToString();
    public string Poti2Text => PotiSteps[Poti2Index].ToString();

    [ObservableProperty]
    private AcquisitionMode acquisitionMode = AcquisitionMode.Stop;

    [ObservableProperty]
    private bool isReconfigDone = false;

    [ObservableProperty]
    private int poti1Index = 0;

    [ObservableProperty]
    private int poti2Index = 0;

    public event Action? DisplayInvalidated;

    private OscilloscopeUdpService? _udpService;
    private AcquisitionEngine? _acquisitionEngine;

    public OscilloscopeViewModel()
    {
        for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
            Channels.Add(new ChannelInfo(channelIndex, AppRes.Color(ChannelColorKeys[channelIndex])));

        TriggerChannel = 0;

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
                "DC" => Coupling == CouplingMode.DC ? CouplingMode.DC_50 : CouplingMode.DC,
                "AC" => Coupling == CouplingMode.AC ? CouplingMode.AC_50 : CouplingMode.AC,
                _    => Coupling
            };
        });
        SetTriggerEdgeCommand = new RelayCommand<string>(triggerEdgeModeString =>
        {
            if (Enum.TryParse<TriggerEdgeMode>(triggerEdgeModeString ?? "Rising", true, out var triggerEdgeMode))
                TriggerEdgeMode = triggerEdgeMode;
        });
        ConnectCommand    = new RelayCommand(async () => await ToggleConnectionAsync());
        DisconnectCommand = new RelayCommand(async () => await ToggleConnectionAsync());
        CycleTriggerChannelCommand  = new RelayCommand(CycleTriggerChannel);
        CycleAcquisitionModeCommand = new RelayCommand(CycleAcquisitionMode);
        ReconfigCommand             = new RelayCommand(async () => await ExecuteReconfigAsync());
        IncreasePoti1Command = new RelayCommand(() => { if (Poti1Index < 9) Poti1Index++; });
        DecreasePoti1Command = new RelayCommand(() => { if (Poti1Index > 0) Poti1Index--; });
        IncreasePoti2Command = new RelayCommand(() => { if (Poti2Index < 9) Poti2Index++; });
        DecreasePoti2Command = new RelayCommand(() => { if (Poti2Index > 0) Poti2Index--; });

        IncreaseTimeDivCommand = new RelayCommand(() =>
        {
            IsTimeDivEntryVisible = false;
            // Snap to the next predefined step above current value.
            float next = TimeDivSteps.FirstOrDefault(s => s > TimeDivSeconds + 1e-9f);
            if (next > 0f) TimeDivSeconds = next;
        });
        DecreaseTimeDivCommand = new RelayCommand(() =>
        {
            IsTimeDivEntryVisible = false;
            // Snap to the next predefined step below current value.
            float prev = TimeDivSteps.LastOrDefault(s => s < TimeDivSeconds - 1e-9f);
            if (prev > 0f) TimeDivSeconds = prev;
        });
        ShowTimeDivEntryCommand = new RelayCommand(() =>
        {
            // Seed entry without the "/div" suffix so it's ready to edit.
            TimeDivEntryText    = TimeDivText.Replace("/div", "");
            IsTimeDivEntryVisible = true;
        });
        CommitTimeDivEntryCommand = new RelayCommand(() =>
        {
            float? parsed = ParseTimeDivEntry(TimeDivEntryText);
            if (parsed.HasValue)
                TimeDivSeconds = parsed.Value;
            IsTimeDivEntryVisible = false;
        });

        OscilloscopePort = Preferences.Get("oscilloscope_port", 12345);

        // Set initial display values
        Display.TimeDivSeconds       = TimeDivSeconds;
        Display.TriggerHorizPosition = TriggerHorizPosition;

        _ = AutoConnectAsync();

        PropertyChanged += (sender, eventArgs) =>
        {
            if (eventArgs.PropertyName == nameof(TimeDivSeconds))
            {
                OnPropertyChanged(nameof(TimeDivSliderLogValue));
                OnPropertyChanged(nameof(TimeDivText));
                OnPropertyChanged(nameof(IncreaseTimeDivButtonBackground));
                OnPropertyChanged(nameof(DecreaseTimeDivButtonBackground));
                Display.TimeDivSeconds = TimeDivSeconds;
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(TriggerHorizPosition))
            {
                // Snap to the nearest grid division (0.1 = 1 div) so the triangle always
                // lands exactly on a gridline regardless of slider thumb inset/precision.
                float snapped = Math.Clamp(MathF.Round(TriggerHorizPosition * 100f) / 100f, 0f, 1f);
                if (MathF.Abs(snapped - TriggerHorizPosition) > 1e-5f)
                {
                    TriggerHorizPosition = snapped; // re-fires handler with exact value
                    return;
                }
                Display.TriggerHorizPosition = TriggerHorizPosition;
                OnPropertyChanged(nameof(TriggerHorizPositionText));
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
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(TriggerLevel))
            {
                Device.TriggerValue = TriggerLevel;
                OnPropertyChanged(nameof(TriggerLevelText));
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
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(AcquisitionMode))
            {
                OnPropertyChanged(nameof(AcquisitionModeText));
                OnPropertyChanged(nameof(AcquisitionModeBackground));
                AcquisitionDisplayState = AcquisitionMode == AcquisitionMode.Run
                    ? AcquisitionDisplayState.Searching
                    : AcquisitionDisplayState.NoData;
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
                _ = AutoConnectAsync();
            }
        };
    }

    // -------------------------------------------------------------------------
    // Connection lifecycle
    // -------------------------------------------------------------------------

    private async Task AutoConnectAsync()
    {
        if (_isAutoConnecting)
            return;

        _isAutoConnecting = true;
        try
        {
            if (IsDataLive)
                await DisconnectAsync();
            await ConnectAsync();
        }
        catch (Exception)
        {
        }
        finally
        {
            _isAutoConnecting = false;
        }
    }

    public async Task ToggleConnectionAsync()
    {
        if (IsDataLive)
            await DisconnectAsync();
        else
            await ConnectAsync();
    }

    private async Task ConnectAsync()
    {
        try
        {
            await ConnectToOscilloscopeInternalAsync(OscilloscopePort);
            IsDataLive = false;
            Preferences.Set("oscilloscope_port", OscilloscopePort);
        }
        catch (Exception exception)
        {
            await ErrorLogger.LogErrorAsync($"Connection failed: {exception.Message}", exception);
            IsDataLive = false;
        }
    }

    private async Task DisconnectAsync()
    {
        try
        {
            _acquisitionEngine?.Reset();
            _acquisitionEngine = null;

            if (_udpService != null)
            {
                _udpService.Stop();
                _udpService.Dispose();
                _udpService = null;
            }

            IsDataLive              = false;
            AcquisitionDisplayState = AcquisitionDisplayState.NoData;
        }
        catch (Exception exception)
        {
            await ErrorLogger.LogErrorAsync($"Disconnect error: {exception.Message}", exception);
        }
    }

    private async Task ConnectToOscilloscopeInternalAsync(int port)
    {
        try
        {
            ITriggerDetector detector = TriggerEdgeMode == TriggerEdgeMode.Rising
                ? new RisingEdgeDetector()
                : new FallingEdgeDetector();

            _acquisitionEngine = new AcquisitionEngine(
                channelCount:        ChannelCount,
                sampleRateHz:        4096,
                timeDivSeconds:      TimeDivSeconds,
                triggerChannelIndex: TriggerChannel,
                triggerLevel:        TriggerLevel,
                detector:            detector);

            _acquisitionEngine.ResultReady += result => MainThread.BeginInvokeOnMainThread(() =>
            {
                AcquisitionDisplayState = result.State;
                LoadAcquisitionResult(result);

                // Reconfigure engine with latest settings before the next cycle starts.
                _acquisitionEngine?.Reconfigure(
                    TimeDivSeconds,
                    TriggerChannel,
                    TriggerLevel,
                    TriggerEdgeMode == TriggerEdgeMode.Rising
                        ? new RisingEdgeDetector()
                        : new FallingEdgeDetector());

                if (AcquisitionMode == AcquisitionMode.Single
                    && result.State == AcquisitionDisplayState.TriggerFound)
                    AcquisitionMode = AcquisitionMode.Stop;
            });

            _udpService = new OscilloscopeUdpService();

            _udpService.FrameReceived += frame => MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_acquisitionEngine == null || AcquisitionMode == AcquisitionMode.Stop)
                    return;
                _acquisitionEngine.FeedSamples(frame);
            });

            _udpService.DataLiveStatusChanged += isLive => MainThread.BeginInvokeOnMainThread(() =>
            {
                IsDataLive = isLive;
                if (!isLive)
                {
                    _acquisitionEngine?.Reset();
                    AcquisitionDisplayState = AcquisitionDisplayState.NoData;
                }
            });

            _udpService.ConnectionError += errorMessage => MainThread.BeginInvokeOnMainThread(async () =>
            {
                await ErrorLogger.LogErrorAsync(errorMessage);
                IsDataLive = false;
                _acquisitionEngine?.Reset();
                AcquisitionDisplayState = AcquisitionDisplayState.NoData;
            });

            _udpService.Start(port);
        }
        catch (Exception exception)
        {
            await ErrorLogger.LogErrorAsync($"Failed to connect: {exception.Message}", exception);
            throw;
        }
    }

    // -------------------------------------------------------------------------
    // Data loading
    // -------------------------------------------------------------------------

    private void LoadAcquisitionResult(AcquisitionResult result)
    {
        for (int ch = 0; ch < ChannelCount; ch++)
        {
            if (ch < result.DisplaySamples.Length)
                Data[ch] = result.DisplaySamples[ch];
        }
        Data.RateHz                  = 4096;
        Display.DisplayFromEnd       = result.DisplayFromEnd;
        Display.TriggerPointIndex    = result.TriggerPointIndex;
        Display.TriggerHorizPosition = TriggerHorizPosition;
        Invalidate();
    }

    // -------------------------------------------------------------------------
    // UI helpers
    // -------------------------------------------------------------------------

    public void ToggleChannel(ChannelInfo channel)
    {
        channel.IsVisible = !channel.IsVisible;
        Display.ChannelVisible[channel.Index] = channel.IsVisible;
        Invalidate();
    }

    public string[] GetChannelColorKeys() => ChannelColorKeys;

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
        if (!IsReconfigDone)
        {
            _ = Application.Current?.MainPage?.DisplayAlert(
                    "Action Required",
                    "Press RECONFIG once before switching mode. RECONFIG might take a few seconds.",
                    "OK");
            return;
        }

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
        IsReconfigDone = true;
    }

    // -------------------------------------------------------------------------
    // Time/Div helpers
    // -------------------------------------------------------------------------

    private static string FormatTimeDivLabel(float seconds)
    {
        if (seconds < 1e-3f)
        {
            int us = Math.Max(1, (int)MathF.Round(seconds * 1_000_000f));
            return $"{us}µs/div";
        }
        if (seconds < 1f)
        {
            float ms = seconds * 1_000f;
            // Show integer for clean values, one decimal otherwise (e.g. 1.5ms/div).
            return MathF.Abs(ms - MathF.Round(ms)) < 0.05f
                ? $"{(int)MathF.Round(ms)}ms/div"
                : $"{ms:F1}ms/div";
        }
        return "1s/div";
    }

    /// <summary>
    /// Parses a user-typed string like "100ms", "0.5s", "500us", "250".
    /// Returns the clamped seconds value, or null on parse failure.
    /// Plain numbers with no unit are treated as seconds.
    /// </summary>
    private static float? ParseTimeDivEntry(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        text = text.Trim().ToLowerInvariant().Replace(" ", "").Replace("/div", "");

        float multiplier = 1f;
        if (text.EndsWith("µs") || text.EndsWith("us"))
        {
            multiplier = 1e-6f;
            text = text.TrimEnd('s').TrimEnd('u').TrimEnd('µ');
        }
        else if (text.EndsWith("ms"))
        {
            multiplier = 1e-3f;
            text = text[..^2];
        }
        else if (text.EndsWith("s"))
        {
            multiplier = 1f;
            text = text[..^1];
        }

        if (!float.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float value))
            return null;

        return Math.Clamp(value * multiplier, 1e-6f, 1.0f);
    }
}
