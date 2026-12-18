using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;
using ohmscilloscope.Services;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// Central ViewModel for the oscilloscope UI.
/// Owns the display models the drawable reads (<see cref="Data"/>, <see cref="Display"/>),
/// runs the connection to the device and exposes bindable state and commands.
/// Exposes state only; colors are chosen in the view.
/// Raises <see cref="DisplayInvalidated"/> whenever the GraphicsView needs a redraw.
/// </summary>
public partial class OscilloscopeViewModel : ObservableObject
{
    public const int   ChannelCount      = 2;
    public const float MinTimeDivSeconds = 1e-6f;
    public const float MaxTimeDivSeconds = 1.0f;
    public const float MaxHoldoffSeconds = 1.0f;

    // Bounds of the log-scale Time/Div slider (see TimeDivSliderLogValue).
    public static readonly double TimeDivSliderMinimum = Math.Log10(MinTimeDivSeconds);
    public static readonly double TimeDivSliderMaximum = Math.Log10(MaxTimeDivSeconds);

    // Trigger level in volts. Like the channel position slider: the slider covers ±5 V around the
    // center of the current field, and releasing it at an edge moves to the next field. Fields
    // -4..4 reach ±25 V, the full display height at 5 V/div, and the slider stays fine enough for
    // small signals.
    public const double TriggerLevelSliderMinimum = -TriggerLevelFieldVolts;
    public const double TriggerLevelSliderMaximum = TriggerLevelFieldVolts;

    private const float TriggerLevelFieldVolts         = 5f;
    private const int   MaxTriggerLevelField           = 4;
    private const float TriggerLevelEdgeToleranceVolts = 0.1f;

    private const float  StepEpsilon         = 1e-9f;   // tolerance when comparing against step values
    private const double MinResultIntervalMs = 16;      // no point in building more than ~60 results/s

    // Time/Div discrete step values (seconds per division)
    public static readonly float[] TimeDivSteps =
    [
        1e-6f, 1e-5f, 1e-4f, 2e-4f, 5e-4f,     // 1µs, 10µs, 100µs, 200µs, 500µs
        1e-3f, 1e-2f, 0.1f,  0.2f,  0.5f, 1.0f  // 1ms, 10ms, 100ms, 200ms, 500ms, 1s
    ];

    // Holdoff discrete step values (seconds); exact values can be typed into the entry
    public static readonly float[] HoldoffSteps =
    [
        0f,                                         // Off
        1e-5f, 2e-5f, 5e-5f, 1e-4f, 2e-4f, 5e-4f,   // 10µs … 500µs
        1e-3f, 2e-3f, 5e-3f, 1e-2f, 2e-2f, 5e-2f,   // 1ms … 50ms
        0.1f,  0.2f,  0.5f,  1.0f                   // 100ms … 1s
    ];

    private static readonly ITriggerDetector RisingDetector  = new RisingEdgeDetector();
    private static readonly ITriggerDetector FallingDetector = new FallingEdgeDetector();

    private readonly IDialogService _dialogService;

    // Coupling in the device. The device may restart or change at any time, so the app sends the
    // coupling after every change and connect, and repeats it until the device confirms it.
    private const int CouplingSyncIntervalMs = 5000;
    private const int MaxConfigAttempts      = 2;      // the packet or its answer can get lost
    private const int ConfigSettleMs         = 3000;   // the stream may pause after a configuration
    private CouplingMode[]? _confirmedCoupling;        // last one the device accepted, null = none yet
    private bool _isCouplingSynced;
    private bool _isConfigRejected;                    // the device said no: repeating does not help
    private bool _isConfigFailureShown;                // one message per problem, not one per attempt
    private bool _isSendingConfig;
    private long _lastConfigTick;

    // Calibration in the device: the newest write and the writes in flight per channel, so
    // neither an older reply nor a read that crossed a write overwrites a newer value; and the
    // loop that reads the factors while the calibration menu is open.
    private const int CalibrationPollMs = 500;
    private readonly int[] _calibrationWriteIds     = new int[ChannelCount];
    private readonly int[] _calibrationWritesActive = new int[ChannelCount];
    private CancellationTokenSource? _calibrationPoll;

    private OscilloscopeUdpService? _udpService;
    private AcquisitionEngine? _acquisitionEngine;

    // --- Hand-over between the UDP process task (feeds the engine) and the main thread ---
    private int _feedMode = (int)AcquisitionMode.Stop;   // AcquisitionMode as seen by the process task
    private AcquisitionResult? _latestResult;            // newest result the UI has not shown yet
    private int  _resultPosted;                          // 1 while a ShowLatestResult call is queued
    private long _lastResultTimestamp;                   // process task only

    // -------------------------------------------------------------------------
    // Bindable state (source-generated properties)
    // -------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AcquisitionModeText))]
    private AcquisitionMode acquisitionMode = AcquisitionMode.Stop;

    [ObservableProperty]
    private AcquisitionDisplayState acquisitionDisplayState = AcquisitionDisplayState.NoData;

    // Where the calibration menu stands with the device, e.g. "Stored on the device."
    [ObservableProperty]
    private string calibrationStatusText = "";

    [ObservableProperty]
    private bool isDataLive;

    // Menu below the acquisition buttons, chosen with the soft keys under the display.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMainPanelActive))]
    [NotifyPropertyChangedFor(nameof(IsMeasurePanelActive))]
    [NotifyPropertyChangedFor(nameof(IsCursorPanelActive))]
    [NotifyPropertyChangedFor(nameof(IsMathPanelActive))]
    [NotifyPropertyChangedFor(nameof(IsCalibrationPanelActive))]
    [NotifyPropertyChangedFor(nameof(IsConnectionPanelActive))]
    [NotifyPropertyChangedFor(nameof(IsAskAiPanelActive))]
    private ControlPanel activePanel = ControlPanel.Main;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsYTMode))]
    [NotifyPropertyChangedFor(nameof(IsXYMode))]
    private DisplayMode displayMode = DisplayMode.YT;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedXChannel))]
    private int xChannelIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedYChannel))]
    private int yChannelIndex = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeDivSliderLogValue))]
    [NotifyPropertyChangedFor(nameof(TimeDivText))]
    [NotifyPropertyChangedFor(nameof(CanIncreaseTimeDiv))]
    [NotifyPropertyChangedFor(nameof(CanDecreaseTimeDiv))]
    private float timeDivSeconds = 1e-3f;   // source of truth: 1µs–1s

    [ObservableProperty]
    private bool isTimeDivEntryVisible;

    [ObservableProperty]
    private string timeDivEntryText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedTriggerChannel))]
    private int triggerChannel;

    // Trigger level in volts (±25 V), set through TriggerLevelSliderValue
    [ObservableProperty]
    private float triggerLevel;

    // Slider position relative to the center of the current field (±5 V)
    [ObservableProperty]
    private float triggerLevelSliderValue;

    private int _triggerLevelField;   // -MaxTriggerLevelField..MaxTriggerLevelField, center at _triggerLevelField × TriggerLevelFieldVolts

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRisingEdge))]
    [NotifyPropertyChangedFor(nameof(IsFallingEdge))]
    private TriggerEdgeMode triggerEdgeMode = TriggerEdgeMode.Rising;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TriggerHorizPositionText))]
    private float triggerHorizPosition = 0.5f;   // 0.0 = left, 0.5 = center, 1.0 = right

    // Minimum time between two trigger events, 0 = off (0–1 s)
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HoldoffText))]
    [NotifyPropertyChangedFor(nameof(CanIncreaseHoldoff))]
    [NotifyPropertyChangedFor(nameof(CanDecreaseHoldoff))]
    private float holdoffSeconds;

    [ObservableProperty]
    private bool isHoldoffEntryVisible;

    [ObservableProperty]
    private string holdoffEntryText = "";

    /// <summary>Raised on the main thread whenever the display needs a redraw.</summary>
    public event Action? DisplayInvalidated;

    // -------------------------------------------------------------------------
    // Models and derived state
    // -------------------------------------------------------------------------

    public ChannelData Data { get; } = new(ChannelCount);
    public DisplaySettings Display { get; } = new(ChannelCount);

    public ObservableCollection<ChannelViewModel> Channels { get; } = [];

    public CursorViewModel Cursors { get; }
    public MeasureViewModel Measurements { get; }
    public MathViewModel MathTrace { get; }
    public AskAiViewModel AskAi { get; }

    // One menu at a time: drives the visibility of the menus and the soft key colors.
    public bool IsMainPanelActive        => ActivePanel == ControlPanel.Main;
    public bool IsMeasurePanelActive     => ActivePanel == ControlPanel.Measure;
    public bool IsCursorPanelActive      => ActivePanel == ControlPanel.Cursor;
    public bool IsMathPanelActive        => ActivePanel == ControlPanel.Math;
    public bool IsCalibrationPanelActive => ActivePanel == ControlPanel.Calibration;
    public bool IsConnectionPanelActive  => ActivePanel == ControlPanel.Connection;
    public bool IsAskAiPanelActive       => ActivePanel == ControlPanel.AskAi;

    // Receive counters for the connection menu. "Too slow" means the app could not keep up,
    // "lost" means the packet never arrived (WiFi). Updated once per second.
    private readonly MeasurementReadout _packetsPerSecond = new("Packets/s");
    private readonly MeasurementReadout _lostPackets      = new("Lost");
    private readonly MeasurementReadout _queueDrops       = new("Too slow");
    private readonly MeasurementReadout _latePackets      = new("Late");
    private readonly MeasurementReadout _invalidPackets   = new("Invalid");
    private readonly MeasurementReadout _socketErrors     = new("Socket errors");

    /// <summary>Lines of the connection menu, in the order shown.</summary>
    public MeasurementReadout[] ConnectionReadouts { get; }

    public string AcquisitionModeText => AcquisitionMode switch
    {
        AcquisitionMode.Run    => "RUN",
        AcquisitionMode.Single => "SINGLE",
        _                      => "STOP"
    };

    // Display mode: drives section visibility and the Y-T / X-Y toggle buttons.
    public bool IsYTMode => DisplayMode == DisplayMode.YT;
    public bool IsXYMode => DisplayMode == DisplayMode.XY;

    public ChannelViewModel SelectedXChannel       => ChannelAt(XChannelIndex);
    public ChannelViewModel SelectedYChannel       => ChannelAt(YChannelIndex);
    public ChannelViewModel SelectedTriggerChannel => ChannelAt(TriggerChannel);

    // Log-scale gateway for the XAML Slider ([TimeDivSliderMinimum .. TimeDivSliderMaximum] → 1µs–1s).
    public float TimeDivSliderLogValue
    {
        get => MathF.Log10(Math.Max(TimeDivSeconds, MinTimeDivSeconds));
        set => TimeDivSeconds = Math.Clamp(MathF.Pow(10f, value), MinTimeDivSeconds, MaxTimeDivSeconds);
    }

    // Time/Div label for any continuous value (e.g. "250µs/div", "10ms/div")
    public string TimeDivText => UnitFormat.FormatTimeDiv(TimeDivSeconds);

    public bool CanIncreaseTimeDiv => TimeDivSeconds < MaxTimeDivSeconds - StepEpsilon;
    public bool CanDecreaseTimeDiv => TimeDivSeconds > MinTimeDivSeconds + StepEpsilon;

    public bool IsRisingEdge  => TriggerEdgeMode == TriggerEdgeMode.Rising;
    public bool IsFallingEdge => TriggerEdgeMode == TriggerEdgeMode.Falling;

    public string TriggerHorizPositionText => $"{(int)MathF.Round(TriggerHorizPosition * 100)}%";

    // Holdoff label, e.g. "Off", "5ms", "14.3ms"
    public string HoldoffText => UnitFormat.FormatHoldoff(HoldoffSeconds);

    public bool CanIncreaseHoldoff => HoldoffSeconds < MaxHoldoffSeconds - StepEpsilon;
    public bool CanDecreaseHoldoff => HoldoffSeconds > 0f;

    public OscilloscopeViewModel(IDialogService dialogService, IFileLauncher fileLauncher)
    {
        _dialogService = dialogService;

        ConnectionReadouts = [_packetsPerSecond, _lostPackets, _queueDrops, _latePackets, _invalidPackets, _socketErrors];

        for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
        {
            var channel = new ChannelViewModel(channelIndex);
            channel.PropertyChanged            += OnChannelPropertyChanged;
            channel.CouplingRequested          += OnCouplingRequested;
            channel.CalibrationFactorRequested += OnCalibrationFactorRequested;
            Channels.Add(channel);

            Display.ChannelVoltScale[channelIndex] = channel.VoltDivVolts;
        }

        Cursors      = new(Display, Channels, () => DisplayInvalidated?.Invoke());
        Measurements = new(Data, Display, Channels);
        MathTrace    = new(Data, Display, Channels, () => DisplayInvalidated?.Invoke());
        AskAi        = new(fileLauncher);

        // Initial display values
        Display.TimeDivSeconds       = TimeDivSeconds;
        Display.TriggerHorizPosition = TriggerHorizPosition;
        Display.Mode                 = DisplayMode;
        Display.XChannel             = XChannelIndex;
        Display.YChannel             = YChannelIndex;

        _ = ConnectAsync();
    }

    // -------------------------------------------------------------------------
    // Property change hooks (called by the generated setters)
    // -------------------------------------------------------------------------

    partial void OnAcquisitionModeChanged(AcquisitionMode value)
    {
        AcquisitionDisplayState = IdleDisplayState();

        // Samples were skipped while stopped: the old capture must not continue
        // across that gap.
        if (Volatile.Read(ref _feedMode) == (int)AcquisitionMode.Stop)
            _acquisitionEngine?.RequestReset();
        Volatile.Write(ref _feedMode, (int)value);

#if ANDROID
        DeviceDisplay.Current.KeepScreenOn = value == AcquisitionMode.Run;
#endif
    }

    partial void OnActivePanelChanged(ControlPanel value)
    {
        Measurements.IsActive = value == ControlPanel.Measure;

        // The factors live in the device: read them while the menu is open.
        _calibrationPoll?.Cancel();
        _calibrationPoll = null;
        if (value == ControlPanel.Calibration)
        {
            _calibrationPoll = new CancellationTokenSource();
            _ = PollCalibrationAsync(_calibrationPoll.Token);
        }
    }

    partial void OnDisplayModeChanged(DisplayMode value)
    {
        Display.Mode = value;
        Invalidate();
    }

    partial void OnXChannelIndexChanged(int value)
    {
        Display.XChannel = value;
        Invalidate();
    }

    partial void OnYChannelIndexChanged(int value)
    {
        Display.YChannel = value;
        Invalidate();
    }

    partial void OnTimeDivSecondsChanged(float value)
    {
        Display.TimeDivSeconds = value;
        PushEngineSettings();
        Invalidate();
    }

    partial void OnTriggerChannelChanged(int value)
    {
        Display.TriggerChannel = value;
        PushEngineSettings();
        Invalidate();
    }

    partial void OnTriggerLevelChanged(float value)
    {
        Display.TriggerLevel = value;
        PushEngineSettings();
        Invalidate();
    }

    partial void OnTriggerLevelSliderValueChanged(float value) =>
        TriggerLevel = _triggerLevelField * TriggerLevelFieldVolts + value;

    partial void OnTriggerEdgeModeChanged(TriggerEdgeMode value) => PushEngineSettings();

    partial void OnTriggerHorizPositionChanged(float value)
    {
        // Snap to whole percent (the resolution of the H-Pos label), so the value is exact
        // regardless of slider thumb inset/precision.
        float snapped = Math.Clamp(MathF.Round(value * 100f) / 100f, 0f, 1f);
        if (MathF.Abs(snapped - value) > 1e-5f)
        {
            TriggerHorizPosition = snapped;   // runs this hook again with the exact value
            return;
        }
        Display.TriggerHorizPosition = value;
        Invalidate();
    }

    partial void OnHoldoffSecondsChanged(float value) => PushEngineSettings();

    private void OnChannelPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (sender is not ChannelViewModel channel)
            return;

        switch (eventArgs.PropertyName)
        {
            case nameof(ChannelViewModel.IsVisible):
                Display.ChannelVisible[channel.Index] = channel.IsVisible;
                EnsureTriggerOnVisibleChannel();
                Cursors.EnsureVisibleChannel();
                Measurements.EnsureVisibleChannel();
                break;
            case nameof(ChannelViewModel.PositionOffset):
                Display.ChannelOffset[channel.Index] = channel.PositionOffset;
                break;
            case nameof(ChannelViewModel.VoltDivVolts):
                Display.ChannelVoltScale[channel.Index] = channel.VoltDivVolts;
                break;
            default:
                return;   // nothing the display shows
        }
        Invalidate();
    }

    // -------------------------------------------------------------------------
    // Commands
    // -------------------------------------------------------------------------

    [RelayCommand]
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

    /// <summary>Soft key: opens its menu, or returns to the main menu if it is open already.</summary>
    [RelayCommand]
    private void TogglePanel(ControlPanel panel) =>
        ActivePanel = ActivePanel == panel ? ControlPanel.Main : panel;

    [RelayCommand]
    private void SetDisplayMode(DisplayMode mode) => DisplayMode = mode;

    [RelayCommand]
    private void CycleXChannel() => XChannelIndex = (XChannelIndex + 1) % Channels.Count;

    [RelayCommand]
    private void CycleYChannel() => YChannelIndex = (YChannelIndex + 1) % Channels.Count;

    [RelayCommand]
    private void IncreaseTimeDiv()
    {
        IsTimeDivEntryVisible = false;
        // Snap to the next predefined step above the current value.
        float next = TimeDivSteps.FirstOrDefault(step => step > TimeDivSeconds + StepEpsilon);
        if (next > 0f)
            TimeDivSeconds = next;
    }

    [RelayCommand]
    private void DecreaseTimeDiv()
    {
        IsTimeDivEntryVisible = false;
        // Snap to the next predefined step below the current value.
        float previous = TimeDivSteps.LastOrDefault(step => step < TimeDivSeconds - StepEpsilon);
        if (previous > 0f)
            TimeDivSeconds = previous;
    }

    [RelayCommand]
    private void ShowTimeDivEntry()
    {
        // Seed entry without the "/div" suffix so it's ready to edit.
        TimeDivEntryText      = TimeDivText.Replace("/div", "");
        IsTimeDivEntryVisible = true;
    }

    [RelayCommand]
    private void CommitTimeDivEntry()
    {
        float? seconds = UnitFormat.ParseSeconds(TimeDivEntryText);
        if (seconds.HasValue)
            TimeDivSeconds = Math.Clamp(seconds.Value, MinTimeDivSeconds, MaxTimeDivSeconds);
        IsTimeDivEntryVisible = false;
    }

    /// <summary>
    /// Released at an edge: move to the next field. The slider jumps back by one field width,
    /// so the thumb lands in the middle and the level stays the same. Only on release, see
    /// <see cref="ChannelViewModel"/> (OffsetDragCompleted).
    /// </summary>
    [RelayCommand]
    private void TriggerLevelDragCompleted()
    {
        if (TriggerLevelSliderValue >= TriggerLevelFieldVolts - TriggerLevelEdgeToleranceVolts
            && _triggerLevelField < MaxTriggerLevelField)
        {
            _triggerLevelField++;
            TriggerLevelSliderValue -= TriggerLevelFieldVolts;
        }
        else if (TriggerLevelSliderValue <= -TriggerLevelFieldVolts + TriggerLevelEdgeToleranceVolts
                 && _triggerLevelField > -MaxTriggerLevelField)
        {
            _triggerLevelField--;
            TriggerLevelSliderValue += TriggerLevelFieldVolts;
        }
    }

    // Only visible channels can be the trigger source; with all channels hidden nothing changes.
    [RelayCommand]
    private void CycleTriggerChannel() =>
        TriggerChannel = ChannelViewModel.NextVisibleIndex(Channels, TriggerChannel) ?? TriggerChannel;

    [RelayCommand]
    private void SetTriggerEdge(TriggerEdgeMode mode) => TriggerEdgeMode = mode;

    [RelayCommand]
    private void IncreaseHoldoff()
    {
        IsHoldoffEntryVisible = false;
        // Snap to the next predefined step above the current value.
        int next = Array.FindIndex(HoldoffSteps, step => step > HoldoffSeconds + StepEpsilon);
        if (next >= 0)
            HoldoffSeconds = HoldoffSteps[next];
    }

    [RelayCommand]
    private void DecreaseHoldoff()
    {
        IsHoldoffEntryVisible = false;
        // Snap to the next predefined step below the current value (down to Off).
        int previous = Array.FindLastIndex(HoldoffSteps, step => step < HoldoffSeconds - StepEpsilon);
        if (previous >= 0)
            HoldoffSeconds = HoldoffSteps[previous];
    }

    [RelayCommand]
    private void ShowHoldoffEntry()
    {
        HoldoffEntryText      = HoldoffSeconds > 0f ? HoldoffText : "";
        IsHoldoffEntryVisible = true;
    }

    [RelayCommand]
    private void CommitHoldoffEntry()
    {
        float? seconds = ParseHoldoffEntry(HoldoffEntryText);
        if (seconds.HasValue)
            HoldoffSeconds = seconds.Value;
        IsHoldoffEntryVisible = false;
    }

    // -------------------------------------------------------------------------
    // Connection lifecycle
    // -------------------------------------------------------------------------

    /// <summary>
    /// Starts listening for the device once, at startup; the connection lives as long as the app.
    /// Until the first frame arrives, the display shows no connection (IsDataLive is false).
    /// </summary>
    private async Task ConnectAsync()
    {
        try
        {
            ConnectToOscilloscope();
        }
        catch (Exception exception)
        {
            await ErrorLogger.LogErrorAsync(
                $"Connection failed on port {OscilloscopeUdpService.DataPort}: {exception.Message}", exception);
        }
    }

    /// <summary>
    /// Creates the engine and the UDP service and starts listening.
    /// Throws when the port cannot be bound; nothing is kept in that case.
    /// </summary>
    private void ConnectToOscilloscope()
    {
        var engine = new AcquisitionEngine(
            channelCount: ChannelCount,
            settings:     CurrentEngineSettings())
        {
            ShouldBuildResult = CanShowResult,
        };
        engine.ResultReady += OnResultReady;

        var udpService = new OscilloscopeUdpService();

        // Raised on the UDP process task: the engine never runs on the main thread.
        udpService.FrameReceived += frame =>
        {
            if (Volatile.Read(ref _feedMode) != (int)AcquisitionMode.Stop)
                engine.FeedSamples(frame);
        };

        udpService.DataLiveStatusChanged += isLive => OnDataLiveStatusChanged(engine, isLive);

        // Raised on the main thread once per second.
        udpService.StatsUpdated += ShowStats;

        // The service has logged the error already.
        udpService.ConnectionError += _ => MainThread.BeginInvokeOnMainThread(() =>
        {
            IsDataLive = false;
            engine.RequestReset();
            AcquisitionDisplayState = AcquisitionDisplayState.NoData;
        });

        try
        {
            udpService.Start();
        }
        catch (Exception)
        {
            udpService.Dispose();
            throw;
        }

        _udpService        = udpService;
        _acquisitionEngine = engine;

        _ = KeepCouplingSyncedAsync();
    }

    /// <summary>Main thread.</summary>
    private void OnDataLiveStatusChanged(AcquisitionEngine engine, bool isLive)
    {
        IsDataLive = isLive;
        if (!isLive)
            engine.RequestReset();

        // Data is back: the device may have restarted meanwhile and lost the coupling. A pause
        // caused by our own configuration does not count, or each one would cause the next.
        if (!isLive && !_isSendingConfig && Environment.TickCount64 - _lastConfigTick > ConfigSettleMs)
            MarkCouplingUnsynced();
        if (isLive && !_isCouplingSynced)
            _ = SyncCouplingAsync();

        // Turn red at once, and leave red when data is back, not only after the next capture.
        AcquisitionDisplayState = IdleDisplayState();
    }

    /// <summary>Main thread. All counters except packets per second count from the start of the app.</summary>
    private void ShowStats(UdpStreamStats stats)
    {
        _packetsPerSecond.ValueText = stats.PacketsPerSecond.ToString();
        _lostPackets.ValueText      = stats.Lost.ToString();
        _queueDrops.ValueText       = stats.QueueDrops.ToString();
        _latePackets.ValueText      = stats.Late.ToString();
        _invalidPackets.ValueText   = stats.Invalid.ToString();
        _socketErrors.ValueText     = stats.SocketErrors.ToString();
    }

    // -------------------------------------------------------------------------
    // Coupling, kept in sync with the device
    // -------------------------------------------------------------------------

    /// <summary>
    /// Main thread, as long as the app runs. Sends the coupling at startup and again every
    /// <see cref="CouplingSyncIntervalMs"/> while no data arrives or the device has not confirmed
    /// it. Without data this also makes the device stream to this app, see the Developer Guide.
    /// </summary>
    private async Task KeepCouplingSyncedAsync()
    {
        while (true)
        {
            if (!IsDataLive)
                MarkCouplingUnsynced();
            if (!_isCouplingSynced && !_isConfigRejected)
                await SyncCouplingAsync();

            await Task.Delay(CouplingSyncIntervalMs);
        }
    }

    private void MarkCouplingUnsynced()
    {
        _isCouplingSynced = false;
        _isConfigRejected = false;
    }

    /// <summary>Main thread. The user pressed a coupling button.</summary>
    private void OnCouplingRequested()
    {
        MarkCouplingUnsynced();
        _isConfigFailureShown = false;
        _ = SyncCouplingAsync();
    }

    /// <summary>
    /// Main thread. Sends the coupling of both channels and handles the answer. Only one runs at a
    /// time: a change made meanwhile is sent by the running one, so the newest coupling wins.
    /// </summary>
    private async Task SyncCouplingAsync()
    {
        var udpService = _udpService;
        if (udpService == null || _isSendingConfig)
            return;

        ConfigStatus status;
        bool isOutdated;
        int  attempt = 0;

        _isSendingConfig = true;
        try
        {
            do
            {
                CouplingMode[] coupling = [Channels[0].Coupling, Channels[1].Coupling];
                status = await udpService.SendConfigAndWaitAckAsync(coupling[0], coupling[1]);
                if (status == ConfigStatus.Ok)
                    _confirmedCoupling = coupling;

                isOutdated = coupling[0] != Channels[0].Coupling || coupling[1] != Channels[1].Coupling;
                attempt    = isOutdated ? 0 : attempt + 1;
            }
            while (isOutdated || (IsTransient(status) && IsDataLive && attempt < MaxConfigAttempts));
        }
        finally
        {
            _isSendingConfig = false;
            _lastConfigTick  = Environment.TickCount64;
        }

        _isCouplingSynced = status == ConfigStatus.Ok;
        _isConfigRejected = !_isCouplingSynced && !IsTransient(status);
        if (_isCouplingSynced)
        {
            _isConfigFailureShown = false;
            return;
        }

        // Show what the device really uses. Pressing the button again retries.
        if (_isConfigRejected && _confirmedCoupling != null)
        {
            for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
                Channels[channelIndex].Coupling = _confirmedCoupling[channelIndex];
        }

        // Without a connection the red border says enough; the coupling follows on connect.
        bool hasAnswered = status < ConfigStatus.NoAck;
        if (_isConfigFailureShown || !(hasAnswered || IsDataLive))
            return;

        _isConfigFailureShown = true;
        await _dialogService.ShowAlertAsync("Coupling not set", ConfigErrorText(status));
    }

    /// <summary>True when sending the same configuration again can succeed.</summary>
    private static bool IsTransient(ConfigStatus status) =>
        status is ConfigStatus.Busy or ConfigStatus.NoAck or ConfigStatus.SendFailed or ConfigStatus.AlreadyRunning;

    private static string ConfigErrorText(ConfigStatus status) => status switch
    {
        ConfigStatus.Invalid        => "The device rejected the settings.",
        ConfigStatus.ApplyFailed    => "The device could not apply the settings.",
        ConfigStatus.CouplingFailed => "The device could not switch the coupling.",
        ConfigStatus.NotReady       => "The device is not ready. Please restart it.",
        ConfigStatus.NoAck          => "No answer from the device. The app keeps trying.",
        ConfigStatus.SendFailed     => "Could not send the settings. The app keeps trying.",
        ConfigStatus.Busy or
        ConfigStatus.AlreadyRunning => "The device is busy. The app keeps trying.",
        _                           => $"The device reported error {(int)status}.",
    };

    // -------------------------------------------------------------------------
    // Calibration, stored in the device
    // -------------------------------------------------------------------------

    /// <summary>
    /// Main thread, while the calibration menu is open. Reads the factors every
    /// <see cref="CalibrationPollMs"/>, so they also appear once the device is connected, and
    /// again after a failed write.
    /// </summary>
    private async Task PollCalibrationAsync(CancellationToken cancellationToken)
    {
        CalibrationStatusText = "Reading the factors from the device…";
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await ReadCalibrationAsync(cancellationToken);
                await Task.Delay(CalibrationPollMs, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // menu closed
        }
    }

    /// <summary>Main thread. One read of both channels; a channel with a write in flight is skipped.</summary>
    private async Task ReadCalibrationAsync(CancellationToken cancellationToken)
    {
        var udpService = _udpService;
        if (udpService == null)
        {
            CalibrationStatusText = "Not connected to the device.";
            return;
        }

        foreach (var channel in Channels)
        {
            if (_calibrationWritesActive[channel.Index] > 0)
                continue;

            int writeId = _calibrationWriteIds[channel.Index];
            var reply   = await udpService.ReadCalibrationAsync(channel.Index);
            if (cancellationToken.IsCancellationRequested)
                return;
            if (writeId != _calibrationWriteIds[channel.Index])
                continue;   // a write started meanwhile: its reply is newer

            if (reply.Status != ConfigStatus.Ok)
            {
                channel.SetCalibrationFactor(float.NaN);
                CalibrationStatusText = CalibrationErrorText(reply.Status, "read");
                return;
            }
            channel.SetCalibrationFactor(reply.Factor);
        }
        CalibrationStatusText = "The factors are stored on the device.";
    }

    /// <summary>
    /// Main thread. Writes a factor the user set to the device.
    /// The channel shows it already; the reply replaces it with the stored value, or with
    /// "unknown" if the write failed.
    /// </summary>
    private async void OnCalibrationFactorRequested(ChannelViewModel channel, float factor)
    {
        int writeId = ++_calibrationWriteIds[channel.Index];

        var udpService = _udpService;
        if (udpService == null)
        {
            channel.SetCalibrationFactor(float.NaN);
            CalibrationStatusText = "Not connected to the device.";
            return;
        }

        CalibrationReply reply;
        _calibrationWritesActive[channel.Index]++;
        try
        {
            reply = await udpService.WriteCalibrationAsync(channel.Index, factor);
        }
        finally
        {
            _calibrationWritesActive[channel.Index]--;
        }

        if (writeId != _calibrationWriteIds[channel.Index])
            return;   // a newer write is on its way

        if (reply.Status == ConfigStatus.Ok)
        {
            channel.SetCalibrationFactor(reply.Factor);
            CalibrationStatusText = "Stored on the device.";
        }
        else
        {
            channel.SetCalibrationFactor(float.NaN);
            CalibrationStatusText = CalibrationErrorText(reply.Status, "stored");
        }
    }

    private static string CalibrationErrorText(ConfigStatus status, string action) => status switch
    {
        ConfigStatus.NoAck          => $"The device did not answer: the factor was not {action}.",
        ConfigStatus.StorageFailed  => $"The device could not access its storage: the factor was not {action}.",
        ConfigStatus.Invalid        => $"The device rejected the request: the factor was not {action}.",
        ConfigStatus.AlreadyRunning => $"The device is busy: the factor was not {action}. Please try again.",
        _                           => $"The factor was not {action} (error {(int)status}).",
    };

    // -------------------------------------------------------------------------
    // Data loading
    // -------------------------------------------------------------------------

    private AcquisitionSettings CurrentEngineSettings() => new(
        TimeDivSeconds,
        TriggerChannel,
        TriggerLevel,
        TriggerEdgeMode == TriggerEdgeMode.Rising ? RisingDetector : FallingDetector,
        HoldoffSeconds);

    /// <summary>The engine applies the settings at the start of its next cycle.</summary>
    private void PushEngineSettings() => _acquisitionEngine?.Configure(CurrentEngineSettings());

    /// <summary>
    /// Process task. Skips building results the UI could not show anyway.
    /// SINGLE never skips: its one trigger must not be missed.
    /// </summary>
    private bool CanShowResult()
    {
        if (Volatile.Read(ref _feedMode) == (int)AcquisitionMode.Single)
            return true;

        return Volatile.Read(ref _latestResult) == null
            && Stopwatch.GetElapsedTime(_lastResultTimestamp).TotalMilliseconds >= MinResultIntervalMs;
    }

    /// <summary>Process task. Only the newest result is kept, with at most one UI call queued.</summary>
    private void OnResultReady(AcquisitionResult result)
    {
        _lastResultTimestamp = Stopwatch.GetTimestamp();

        // SINGLE: stop feeding right here, so no later result can replace this one.
        if (result.State == AcquisitionDisplayState.TriggerFound)
            Interlocked.CompareExchange(ref _feedMode, (int)AcquisitionMode.Stop, (int)AcquisitionMode.Single);

        Interlocked.Exchange(ref _latestResult, result);
        if (Interlocked.Exchange(ref _resultPosted, 1) == 0)
            MainThread.BeginInvokeOnMainThread(ShowLatestResult);
    }

    private void ShowLatestResult()
    {
        Volatile.Write(ref _resultPosted, 0);

        var result = Interlocked.Exchange(ref _latestResult, null);
        if (result == null || AcquisitionMode == AcquisitionMode.Stop)
            return;

        AcquisitionDisplayState = result.State;
        LoadAcquisitionResult(result);

        if (AcquisitionMode == AcquisitionMode.Single
            && result.State == AcquisitionDisplayState.TriggerFound)
            AcquisitionMode = AcquisitionMode.Stop;
    }

    private void LoadAcquisitionResult(AcquisitionResult result)
    {
        for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
        {
            if (channelIndex < result.DisplaySamples.Length)
                Data[channelIndex] = result.DisplaySamples[channelIndex];
        }
        Data.RateHz                    = result.SampleRateHz;
        Display.DisplayFromEnd         = result.DisplayFromEnd;
        Display.TriggerPointIndex      = result.TriggerPointIndex;
        Display.TriggerSubSampleOffset = result.TriggerSubSampleOffset;
        MathTrace.Recompute();
        Measurements.NotifyNewCapture();
        Invalidate();
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Redraws the display. Cursor and measurement readouts derive from the same display
    /// state as the drawing, so they are updated here too.
    /// </summary>
    private void Invalidate()
    {
        Cursors.Refresh();
        Measurements.Refresh();
        DisplayInvalidated?.Invoke();
    }

    /// <summary>State shown while no capture result is on screen.</summary>
    private AcquisitionDisplayState IdleDisplayState()
    {
        if (!IsDataLive)
            return AcquisitionDisplayState.NoData;

        return AcquisitionMode == AcquisitionMode.Stop
            ? AcquisitionDisplayState.Stopped
            : AcquisitionDisplayState.Searching;
    }

    private ChannelViewModel ChannelAt(int index) => Channels[Math.Clamp(index, 0, Channels.Count - 1)];

    /// <summary>
    /// Moves the trigger off a hidden channel onto a visible one. With all channels hidden
    /// it stays where it is, and its badge shows that channel greyed out.
    /// </summary>
    private void EnsureTriggerOnVisibleChannel()
    {
        if (!SelectedTriggerChannel.IsVisible)
            CycleTriggerChannel();
    }

    /// <summary>
    /// Parses a holdoff entry: "off", empty or 0 switch it off, otherwise a time like
    /// "355ms", "14,3 ms" or "0.2s". Returns null on parse failure.
    /// </summary>
    private static float? ParseHoldoffEntry(string text)
    {
        if (text.Trim().ToLowerInvariant() is "" or "off")
            return 0f;

        float? seconds = UnitFormat.ParseSeconds(text);
        return seconds.HasValue ? Math.Clamp(seconds.Value, 0f, MaxHoldoffSeconds) : null;
    }
}
