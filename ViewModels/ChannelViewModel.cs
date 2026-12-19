using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// One input channel in the control panel: visibility, position, coupling, Volt/Div and the
/// factor of the calibration menu. The device stores the factor: this ViewModel only shows it
/// and asks for changes (<see cref="CalibrationFactorRequested"/>).
/// Exposes state only; the view derives the channel's colors from <see cref="Index"/>.
/// </summary>
public partial class ChannelViewModel : ObservableObject
{
    public const float MinVoltDiv = 0.01f;
    public const float MaxVoltDiv = 5.0f;

    // Bounds of the log-mapped Volt/Div slider (see VoltDivSliderLogValue).
    public static readonly double VoltDivSliderMinimum = Math.Log10(MinVoltDiv);
    public static readonly double VoltDivSliderMaximum = Math.Log10(MaxVoltDiv);

    // Position offset in divisions (display height = 10 div). Each half of the slider covers half a
    // screen around the center of the current field; releasing the slider at an edge moves to the
    // next field, so fields -2..2 reach ±15 div without making the slider more sensitive.
    public const double OffsetSliderMinimum = -OffsetFieldDiv;
    public const double OffsetSliderMaximum = OffsetFieldDiv;

    private const float OffsetFieldDiv        = 5f;
    private const int   MaxOffsetField        = 2;
    private const float FieldEdgeToleranceDiv = 0.1f;
    private const float OffsetEpsilonDiv      = 0.01f;   // suppresses sub-pixel jitter

    // Calibration factor, stored in the device: ×1.000 changes nothing. Fine enough to match a
    // known signal; exact values can be typed into the entry.
    public const float  MinCalibrationFactor      = 0.5f;
    public const float  MaxCalibrationFactor      = 2.0f;
    public const float  CalibrationFactorStep     = 0.001f;
    private const int   CalibrationFactorDecimals = 3;

    private const float VoltDivEpsilon = 1e-5f;

    // Display-side Volt/Div in V/div (never sent to the device).
    // The < > buttons jump along this 1-2-5 sequence; slider and typed entry move
    // on the finer 2-significant-digit grid (see QuantizeVoltDiv).
    private static readonly float[] VoltDivButtonSteps = [0.01f, 0.02f, 0.05f, 0.1f, 0.2f, 0.5f, 1.0f, 2.0f, 5.0f];

    // A hidden channel collapses its settings in the view; only badge and offset slider stay.
    [ObservableProperty]
    private bool isVisible = true;

    [ObservableProperty]
    private bool isVoltDivEntryVisible;

    [ObservableProperty]
    private string voltDivEntryText = "";

    // Not [ObservableProperty]: NaN = not known from the device, and values stay on the 0.001
    // grid (ClampCalibrationFactor).
    private float _calibrationFactor = float.NaN;

    [ObservableProperty]
    private bool isCalibrationFactorEntryVisible;

    [ObservableProperty]
    private string calibrationFactorEntryText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAcActive))]
    [NotifyPropertyChangedFor(nameof(IsDcActive))]
    private CouplingMode coupling = CouplingMode.DC;

    // Not [ObservableProperty]: custom epsilon check to suppress sub-pixel jitter.
    private float _positionOffset;
    private float _offsetSliderValue;

    private int _offsetField;   // -MaxOffsetField..MaxOffsetField, center at _offsetField × OffsetFieldDiv

    // Not [ObservableProperty]: setter applies quantization before storing.
    // Default 0.5 V/div: the display covers ±2.5 V.
    private float _voltDivVolts = 0.5f;

    public int Index { get; }
    public string DisplayNumber { get; }

    /// <summary>Vertical position of the channel's zero line in divisions (±15 div).</summary>
    public float PositionOffset
    {
        get => _positionOffset;
        private set
        {
            if (Math.Abs(_positionOffset - value) < OffsetEpsilonDiv) return;
            SetProperty(ref _positionOffset, value);
        }
    }

    /// <summary>Slider position relative to the center of the current field (±5 div).</summary>
    public float OffsetSliderValue
    {
        get => _offsetSliderValue;
        set
        {
            if (Math.Abs(_offsetSliderValue - value) < OffsetEpsilonDiv) return;
            SetProperty(ref _offsetSliderValue, value);
            PositionOffset = _offsetField * OffsetFieldDiv + value;
        }
    }

    /// <summary>
    /// The device's factor for this channel, edited in the calibration menu. NaN while it is
    /// not known from the device.
    /// </summary>
    public float CalibrationFactor => _calibrationFactor;

    /// <summary>False until the factor was read from the device.</summary>
    public bool IsCalibrationFactorKnown => !float.IsNaN(_calibrationFactor);

    /// <summary>
    /// Raised when the user presses a coupling button. The main ViewModel sends the coupling to
    /// the device. Not raised when the main ViewModel itself sets <see cref="Coupling"/>.
    /// </summary>
    public event Action? CouplingRequested;

    /// <summary>
    /// Raised when the user changes the factor: channel, new factor. The main ViewModel writes it
    /// to the device and reports the stored value back with <see cref="SetCalibrationFactor"/>.
    /// </summary>
    public event Action<ChannelViewModel, float>? CalibrationFactorRequested;

    public float VoltDivVolts
    {
        get => _voltDivVolts;
        set
        {
            float quantized = QuantizeVoltDiv(value, roundUp: false);
            if (MathF.Abs(_voltDivVolts - quantized) < 1e-6f) return;
            _voltDivVolts = quantized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(VoltDivSliderLogValue));
            OnPropertyChanged(nameof(VoltDivText));
            OnPropertyChanged(nameof(IsIncreaseVoltDivActive));
            OnPropertyChanged(nameof(IsDecreaseVoltDivActive));
        }
    }

    // Log-mapped slider gateway: [VoltDivSliderMinimum .. VoltDivSliderMaximum] covers MinVoltDiv .. MaxVoltDiv.
    // The VoltDivVolts setter snaps onto the grid and re-raises this property,
    // so the slider thumb settles on the quantized position.
    public float VoltDivSliderLogValue
    {
        get => MathF.Log10(_voltDivVolts);
        set => VoltDivVolts = MathF.Pow(10f, value);
    }

    public string VoltDivText => UnitFormat.FormatVoltDiv(_voltDivVolts);

    public string CalibrationFactorText =>
        IsCalibrationFactorKnown ? UnitFormat.FormatFactor(CalibrationFactor) : UnitFormat.NoValue;

    /// <summary>True when the channel has a factor other than ×1.000.</summary>
    public bool IsCalibrated => IsCalibrationFactorKnown && CalibrationFactor != 1f;

    // Active controls are drawn in the channel color. They are collapsed while the channel is
    // hidden, so they need no hidden state of their own.
    public bool IsIncreaseVoltDivActive => _voltDivVolts < MaxVoltDiv - VoltDivEpsilon;
    public bool IsDecreaseVoltDivActive => _voltDivVolts > MinVoltDiv + VoltDivEpsilon;
    public bool IsAcActive              => Coupling == CouplingMode.AC;
    public bool IsDcActive              => Coupling == CouplingMode.DC;

    public bool IsIncreaseCalibrationFactorActive => IsCalibrationFactorKnown && CalibrationFactor < MaxCalibrationFactor;
    public bool IsDecreaseCalibrationFactorActive => IsCalibrationFactorKnown && CalibrationFactor > MinCalibrationFactor;

    public ChannelViewModel(int index)
    {
        Index = index;
        DisplayNumber = (index + 1).ToString();
    }

    // -------------------------------------------------------------------------
    // Commands
    // -------------------------------------------------------------------------

    [RelayCommand]
    private void ToggleVisibility() => IsVisible = !IsVisible;

    /// <summary>
    /// Released at an edge: move to the next field. The slider jumps back by one field width,
    /// so the thumb lands in the middle and the offset stays the same.
    /// Only on release: on Android the value follows the absolute finger position, a jump
    /// while dragging would snap straight back to the edge and run through all fields.
    /// </summary>
    [RelayCommand]
    private void OffsetDragCompleted()
    {
        if (OffsetSliderValue >= OffsetFieldDiv - FieldEdgeToleranceDiv && _offsetField < MaxOffsetField)
        {
            _offsetField++;
            OffsetSliderValue -= OffsetFieldDiv;
        }
        else if (OffsetSliderValue <= -OffsetFieldDiv + FieldEdgeToleranceDiv && _offsetField > -MaxOffsetField)
        {
            _offsetField--;
            OffsetSliderValue += OffsetFieldDiv;
        }
    }

    [RelayCommand]
    private void SetCoupling(CouplingMode mode)
    {
        Coupling = mode;
        CouplingRequested?.Invoke();   // also for the active mode: pressing it again retries
    }

    [RelayCommand]
    private void IncreaseVoltDiv()
    {
        IsVoltDivEntryVisible = false;
        // Snap to the next 1-2-5 step above the current value.
        float next = VoltDivButtonSteps.FirstOrDefault(step => step > _voltDivVolts + VoltDivEpsilon);
        if (next > 0f)
            VoltDivVolts = next;
    }

    [RelayCommand]
    private void DecreaseVoltDiv()
    {
        IsVoltDivEntryVisible = false;
        // Snap to the next 1-2-5 step below the current value.
        float previous = VoltDivButtonSteps.LastOrDefault(step => step < _voltDivVolts - VoltDivEpsilon);
        if (previous > 0f)
            VoltDivVolts = previous;
    }

    [RelayCommand]
    private void ShowVoltDivEntry()
    {
        // Seed entry without the "/div" suffix so it's ready to edit.
        VoltDivEntryText      = VoltDivText.Replace("/div", "");
        IsVoltDivEntryVisible = true;
    }

    [RelayCommand]
    private void CommitVoltDivEntry()
    {
        float? volts = UnitFormat.ParseVolts(VoltDivEntryText);
        if (volts.HasValue)
            VoltDivVolts = QuantizeVoltDiv(volts.Value, roundUp: true);   // also clamps the range
        IsVoltDivEntryVisible = false;
    }

    [RelayCommand]
    private void IncreaseCalibrationFactor()
    {
        IsCalibrationFactorEntryVisible = false;
        if (IsCalibrationFactorKnown)
            RequestCalibrationFactor(CalibrationFactor + CalibrationFactorStep);
    }

    [RelayCommand]
    private void DecreaseCalibrationFactor()
    {
        IsCalibrationFactorEntryVisible = false;
        if (IsCalibrationFactorKnown)
            RequestCalibrationFactor(CalibrationFactor - CalibrationFactorStep);
    }

    [RelayCommand]
    private void ShowCalibrationFactorEntry()
    {
        // Seed entry without the "×" so it's ready to edit; an unknown factor starts at 1.000.
        CalibrationFactorEntryText      = UnitFormat.FormatFactor(IsCalibrationFactorKnown ? CalibrationFactor : 1f).TrimStart('×');
        IsCalibrationFactorEntryVisible = true;
    }

    [RelayCommand]
    private void CommitCalibrationFactorEntry()
    {
        float? factor = UnitFormat.ParseFactor(CalibrationFactorEntryText);
        if (factor.HasValue)
            RequestCalibrationFactor(factor.Value);
        IsCalibrationFactorEntryVisible = false;
    }

    [RelayCommand]
    private void ResetCalibrationFactor()
    {
        IsCalibrationFactorEntryVisible = false;
        RequestCalibrationFactor(1f);
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Shows the new factor at once and asks the main ViewModel to store it in the device.
    /// The device's reply then sets the stored value, or NaN if it failed.
    /// </summary>
    private void RequestCalibrationFactor(float factor)
    {
        float clamped = ClampCalibrationFactor(factor);
        SetCalibrationFactor(clamped);
        CalibrationFactorRequested?.Invoke(this, clamped);
    }

    /// <summary>
    /// Sets the shown factor, clamped with <see cref="ClampCalibrationFactor"/>. NaN marks it as
    /// unknown (not read from the device, or the device did not answer).
    /// </summary>
    public void SetCalibrationFactor(float factor)
    {
        float value = float.IsNaN(factor) ? float.NaN : ClampCalibrationFactor(factor);
        if (_calibrationFactor.Equals(value)) return;   // Equals: NaN equals NaN
        _calibrationFactor = value;
        RaiseCalibrationFactorChanged();
    }

    private void RaiseCalibrationFactorChanged()
    {
        OnPropertyChanged(nameof(CalibrationFactor));
        OnPropertyChanged(nameof(IsCalibrationFactorKnown));
        OnPropertyChanged(nameof(CalibrationFactorText));
        OnPropertyChanged(nameof(IsCalibrated));
        OnPropertyChanged(nameof(IsIncreaseCalibrationFactorActive));
        OnPropertyChanged(nameof(IsDecreaseCalibrationFactorActive));
    }

    /// <summary>
    /// Clamps a calibration factor to its limits and rounds it to three decimals, so repeated
    /// steps do not add up float errors. Non-finite values (e.g. a broken entry) become 1.
    /// </summary>
    public static float ClampCalibrationFactor(float factor) =>
        float.IsFinite(factor)
            ? Math.Clamp(MathF.Round(factor, CalibrationFactorDecimals), MinCalibrationFactor, MaxCalibrationFactor)
            : 1f;

    /// <summary>
    /// The first visible channel after <paramref name="start"/>, wrapping around and ending
    /// with <paramref name="start"/> itself. Null when all channels are hidden.
    /// Used by every source selector (trigger, cursor, measure): only visible channels can be a source.
    /// </summary>
    public static int? NextVisibleIndex(IReadOnlyList<ChannelViewModel> channels, int start)
    {
        for (int step = 1; step <= channels.Count; step++)
        {
            int index = (start + step) % channels.Count;
            if (channels[index].IsVisible)
                return index;
        }
        return null;
    }

    /// <summary>
    /// Snaps a volts/div value onto the 2-significant-digit grid: the quantum is 10%
    /// of the current decade (1 mV in [10,100) mV, 10 mV in [0.1,1) V, 0.1 V in [1,5] V).
    /// Typed entry values round up to the next grid value; everything else rounds to nearest.
    /// </summary>
    private static float QuantizeVoltDiv(float volts, bool roundUp)
    {
        volts = Math.Clamp(volts, MinVoltDiv, MaxVoltDiv);
        double decade  = Math.Pow(10, Math.Floor(Math.Log10(volts)));
        double quantum = decade / 10.0;
        double units   = volts / quantum;
        // Epsilon keeps values already on the grid from being bumped up a step.
        double snapped = roundUp ? Math.Ceiling(units - 1e-4) : Math.Round(units);
        return (float)Math.Clamp(snapped * quantum, MinVoltDiv, MaxVoltDiv);
    }
}
