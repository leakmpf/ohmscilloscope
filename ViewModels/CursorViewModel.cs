using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// The cursor menu: two time cursors (X1, X2) and two voltage cursors (Y1, Y2).
/// Positions are screen divisions, so a cursor stays where it is when the time base changes
/// and its readout follows. The cursors are drawn only while this menu is open.
/// </summary>
public partial class CursorViewModel : ChannelSourceViewModel
{
    public const double XMinimumDiv = 0;
    public const double XMaximumDiv = DisplaySettings.GridDivisions;
    public const double YMinimumDiv = -DisplaySettings.GridDivisions / 2.0;
    public const double YMaximumDiv = DisplaySettings.GridDivisions / 2.0;

    private readonly Action _redraw;
    private bool _isActive;

    // -------------------------------------------------------------------------
    // Bindable state (source-generated properties)
    // -------------------------------------------------------------------------

    [ObservableProperty]
    private bool isXEnabled = true;

    [ObservableProperty]
    private bool isYEnabled = true;

    // Default positions leave the trace in the middle readable.
    [ObservableProperty]
    private float x1Div = 3f;

    [ObservableProperty]
    private float x2Div = 7f;

    [ObservableProperty]
    private float y1Div = -2f;

    [ObservableProperty]
    private float y2Div = 2f;

    // Readouts, derived from the positions and the display settings (see Refresh).
    [ObservableProperty]
    private string x1Text = UnitFormat.NoValue;

    [ObservableProperty]
    private string x2Text = UnitFormat.NoValue;

    [ObservableProperty]
    private string deltaXText = UnitFormat.NoValue;

    [ObservableProperty]
    private string inverseDeltaXText = UnitFormat.NoValue;

    [ObservableProperty]
    private string y1Text = UnitFormat.NoValue;

    [ObservableProperty]
    private string y2Text = UnitFormat.NoValue;

    [ObservableProperty]
    private string deltaYText = UnitFormat.NoValue;

    /// <param name="redraw">Asks the view for a redraw after a cursor moved.</param>
    public CursorViewModel(DisplaySettings display, IReadOnlyList<ChannelViewModel> channels, Action redraw)
        : base(display, channels)
    {
        _redraw = redraw;
        Apply();
    }

    /// <summary>Set by the main ViewModel while the cursor menu is shown.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            Apply();
        }
    }

    // -------------------------------------------------------------------------
    // Property change hooks (called by the generated setters)
    // -------------------------------------------------------------------------

    partial void OnIsXEnabledChanged(bool value) => Apply();
    partial void OnIsYEnabledChanged(bool value) => Apply();
    partial void OnX1DivChanged(float value)     => Apply();
    partial void OnX2DivChanged(float value)     => Apply();
    partial void OnY1DivChanged(float value)     => Apply();
    partial void OnY2DivChanged(float value)     => Apply();

    protected override void OnSourceChanged() => Refresh();

    // -------------------------------------------------------------------------
    // Commands
    // -------------------------------------------------------------------------

    [RelayCommand]
    private void ToggleX() => IsXEnabled = !IsXEnabled;

    [RelayCommand]
    private void ToggleY() => IsYEnabled = !IsYEnabled;

    // -------------------------------------------------------------------------
    // Readouts
    // -------------------------------------------------------------------------

    /// <summary>
    /// Updates the readouts. Called after own changes and by the main ViewModel whenever the
    /// time base, H-Pos or a channel's scale or position changes.
    /// </summary>
    public void Refresh()
    {
        // X: time relative to the trigger position (H-Pos), like the time axis of a bench scope.
        double triggerDiv = Display.TriggerHorizPosition * DisplaySettings.GridDivisions;
        double x1Seconds  = (X1Div - triggerDiv) * Display.TimeDivSeconds;
        double x2Seconds  = (X2Div - triggerDiv) * Display.TimeDivSeconds;
        double deltaX     = x2Seconds - x1Seconds;

        X1Text            = UnitFormat.FormatSi(x1Seconds, "s");
        X2Text            = UnitFormat.FormatSi(x2Seconds, "s");
        DeltaXText        = UnitFormat.FormatSi(deltaX, "s");
        InverseDeltaXText = deltaX != 0 ? UnitFormat.FormatSi(1 / Math.Abs(deltaX), "Hz") : UnitFormat.NoValue;

        // Y: voltage of the source channel at the ADC, like Volt/Div: the screen position
        // minus the channel's zero line, scaled by its Volt/Div.
        int    channelIndex = ChannelIndex;
        double offsetDiv    = Display.ChannelOffset[channelIndex];
        double voltsPerDiv  = Display.ChannelVoltScale[channelIndex];
        double y1Volts      = (Y1Div - offsetDiv) * voltsPerDiv;
        double y2Volts      = (Y2Div - offsetDiv) * voltsPerDiv;

        Y1Text     = UnitFormat.FormatSi(y1Volts, "V");
        Y2Text     = UnitFormat.FormatSi(y2Volts, "V");
        DeltaYText = UnitFormat.FormatSi(y2Volts - y1Volts, "V");
    }

    /// <summary>Hands positions and visibility to the drawable and redraws.</summary>
    private void Apply()
    {
        Display.ShowCursorX = _isActive && IsXEnabled;
        Display.ShowCursorY = _isActive && IsYEnabled;
        Display.CursorX1Div = X1Div;
        Display.CursorX2Div = X2Div;
        Display.CursorY1Div = Y1Div;
        Display.CursorY2Div = Y2Div;

        Refresh();
        _redraw();
    }
}
