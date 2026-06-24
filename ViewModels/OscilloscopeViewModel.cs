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
    public ICommand SetTriggerEdgeCommand { get; }
    public ICommand CycleTriggerChannelCommand { get; }
    public ICommand SetDisplayModeCommand { get; }
    public ICommand CycleXChannelCommand { get; }
    public ICommand CycleYChannelCommand { get; }
    public ICommand CycleAcquisitionModeCommand { get; }
    public ICommand ReconfigCommand { get; }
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
    private int triggerChannel;

    [ObservableProperty]
    private float triggerLevel;

    [ObservableProperty]
    private TriggerEdgeMode triggerEdgeMode = TriggerEdgeMode.Rising;

    [ObservableProperty]
    private DisplayMode displayMode = DisplayMode.YT;

    [ObservableProperty]
    private int xChannelIndex = 0;

    [ObservableProperty]
    private int yChannelIndex = 1;

    [ObservableProperty]
    private int oscilloscopePort = 12345;

    [ObservableProperty]
    private bool isDataLive;

    // Reentrancy guard for AutoConnectAsync; internal only, not bound to the UI.
    private bool _isAutoConnecting = false;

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

    public Color RisingEdgeButtonBackground  => TriggerEdgeMode == TriggerEdgeMode.Rising  ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color FallingEdgeButtonBackground => TriggerEdgeMode == TriggerEdgeMode.Falling ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    // Display mode: drives section visibility and the Y-T / X-Y toggle buttons.
    public bool IsYTMode => DisplayMode == DisplayMode.YT;
    public bool IsXYMode => DisplayMode == DisplayMode.XY;

    public Color YTModeButtonBackground => DisplayMode == DisplayMode.YT ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");
    public Color XYModeButtonBackground => DisplayMode == DisplayMode.XY ? AppRes.Color("Accent") : AppRes.Color("OscControlBg");

    public ChannelInfo SelectedXChannel => Channels[Math.Clamp(XChannelIndex, 0, Channels.Count - 1)];
    public ChannelInfo SelectedYChannel => Channels[Math.Clamp(YChannelIndex, 0, Channels.Count - 1)];

    public Color ReconfigButtonBackground => AppRes.Color("Accent");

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

    [ObservableProperty]
    private AcquisitionMode acquisitionMode = AcquisitionMode.Stop;

    [ObservableProperty]
    private bool isReconfigDone = false;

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
                else if (args.PropertyName == nameof(ChannelInfo.VoltDivVolts))
                {
                    Display.ChannelVoltScale[channel.Index] = channel.VoltDivVolts;
                    Invalidate();
                }
                else if (args.PropertyName == nameof(ChannelInfo.Coupling))
                {
                    if (channel.Index == 0) Device.Coupling = channel.Coupling;
                    Invalidate();
                }
            };
        }

        // Commands
        ToggleChannelCommand = new RelayCommand<ChannelInfo>(channel => { if (channel is not null) ToggleChannel(channel); });
        SetTriggerEdgeCommand = new RelayCommand<string>(triggerEdgeModeString =>
        {
            if (Enum.TryParse<TriggerEdgeMode>(triggerEdgeModeString ?? "Rising", true, out var triggerEdgeMode))
                TriggerEdgeMode = triggerEdgeMode;
        });
        CycleTriggerChannelCommand  = new RelayCommand(CycleTriggerChannel);
        SetDisplayModeCommand = new RelayCommand<string>(displayModeString =>
        {
            if (Enum.TryParse<DisplayMode>(displayModeString ?? "YT", true, out var mode))
                DisplayMode = mode;
        });
        CycleXChannelCommand = new RelayCommand(() =>
        {
            if (Channels.Count == 0) return;
            XChannelIndex = (XChannelIndex + 1) % Channels.Count;
        });
        CycleYChannelCommand = new RelayCommand(() =>
        {
            if (Channels.Count == 0) return;
            YChannelIndex = (YChannelIndex + 1) % Channels.Count;
        });
        CycleAcquisitionModeCommand = new RelayCommand(CycleAcquisitionMode);
        ReconfigCommand             = new RelayCommand(async () => await ExecuteReconfigAsync());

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
        Display.Mode                 = DisplayMode;
        Display.XChannel             = XChannelIndex;
        Display.YChannel             = YChannelIndex;
        for (int i = 0; i < ChannelCount; i++)
            Display.ChannelVoltScale[i] = Channels[i].VoltDivVolts;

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
            else if (eventArgs.PropertyName == nameof(TriggerChannel))
            {
                Device.TriggerChannel = TriggerChannel;
                OnPropertyChanged(nameof(SelectedTriggerChannel));
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(TriggerLevel))
            {
                Device.TriggerValue = TriggerLevel;
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(TriggerEdgeMode))
            {
                Device.TriggerEdgeMode = TriggerEdgeMode;
                OnPropertyChanged(nameof(RisingEdgeButtonBackground));
                OnPropertyChanged(nameof(FallingEdgeButtonBackground));
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(DisplayMode))
            {
                Display.Mode = DisplayMode;
                OnPropertyChanged(nameof(IsYTMode));
                OnPropertyChanged(nameof(IsXYMode));
                OnPropertyChanged(nameof(YTModeButtonBackground));
                OnPropertyChanged(nameof(XYModeButtonBackground));
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(XChannelIndex))
            {
                Display.XChannel = XChannelIndex;
                OnPropertyChanged(nameof(SelectedXChannel));
                Invalidate();
            }
            else if (eventArgs.PropertyName == nameof(YChannelIndex))
            {
                Display.YChannel = YChannelIndex;
                OnPropertyChanged(nameof(SelectedYChannel));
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
                sampleRateHz:        OscilloscopeUdpService.SampleRateHz,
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
        Data.RateHz                     = OscilloscopeUdpService.SampleRateHz;
        Display.DisplayFromEnd          = result.DisplayFromEnd;
        Display.TriggerPointIndex       = result.TriggerPointIndex;
        Display.TriggerSubSampleOffset  = result.TriggerSubSampleOffset;
        Display.TriggerHorizPosition    = TriggerHorizPosition;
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
                Channels[0].GainValue,
                Channels[1].GainValue,
                Channels[0].Coupling,
                Channels[1].Coupling);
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
            // Invariant format so the label round-trips through ParseTimeDivEntry
            // regardless of the OS decimal separator.
            return MathF.Abs(ms - MathF.Round(ms)) < 0.05f
                ? $"{(int)MathF.Round(ms)}ms/div"
                : $"{ms.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}ms/div";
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

        // Accept ',' as decimal separator (comma-decimal keyboards/numpads).
        text = text.Trim().ToLowerInvariant().Replace(" ", "").Replace("/div", "").Replace(',', '.');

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
