using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// One input channel in the control panel: visibility, position, coupling, gain, Volt/Div
/// and the gain correction per gain step of the calibration menu.
/// Exposes state only; the view derives the channel's colors from <see cref="Index"/>.
/// </summary>
public partial class ChannelViewModel : ObservableObject
{
    public const float MinVoltDiv = 0.01f;
    public const float MaxVoltDiv = 2.0f;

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

    // Gain correction (see GainCalibration): wide enough for any board tolerance, fine enough
    // for a calibration against a generator. Exact values can be typed into the entry.
    public const float  MinGainCorrection      = 0.5f;
    public const float  MaxGainCorrection      = 2.0f;
    public const float  GainCorrectionStep     = 0.001f;
    private const int   GainCorrectionDecimals = 3;

    private const float VoltDivEpsilon = 1e-5f;

    // Gain steps of the analog front end: the input range in volts, and the poti value that
    // RECONFIG sends for it (index = gain step). The poti values were set for the analog board.
    // From 10 V on the poti is at its end (1023), so these ranges reach the device with the
    // same setting; each still has its own correction factor.
    private static readonly float[]  GainRangeSteps = [1f,  2f,  3f,  5f,  8f,  10f,  12f,  16f,  24f];
    private static readonly ushort[] GainPotiSteps  = [230, 650, 750, 900, 950, 1023, 1023, 1023, 1023];

    private static readonly int MaxGainIndex = GainRangeSteps.Length - 1;

    // Display-side Volt/Div in V/div (never sent to hardware).
    // The < > buttons jump along this 1-2-5 sequence; slider and typed entry move
    // on the finer 2-significant-digit grid (see QuantizeVoltDiv).
    private static readonly float[] VoltDivButtonSteps = [0.01f, 0.02f, 0.05f, 0.1f, 0.2f, 0.5f, 1.0f, 2.0f];

    // A hidden channel collapses its settings in the view; only badge and offset slider stay.
    [ObservableProperty]
    private bool isVisible = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GainValue))]
    [NotifyPropertyChangedFor(nameof(GainRangeVolts))]
    [NotifyPropertyChangedFor(nameof(GainText))]
    [NotifyPropertyChangedFor(nameof(IsIncreaseGainActive))]
    [NotifyPropertyChangedFor(nameof(IsDecreaseGainActive))]
    [NotifyPropertyChangedFor(nameof(IsGainReconfigPending))]
    [NotifyPropertyChangedFor(nameof(GainCorrection))]
    [NotifyPropertyChangedFor(nameof(GainCorrectionText))]
    [NotifyPropertyChangedFor(nameof(IsGainCorrected))]
    [NotifyPropertyChangedFor(nameof(IsIncreaseGainCorrectionActive))]
    [NotifyPropertyChangedFor(nameof(IsDecreaseGainCorrectionActive))]
    private int gainIndex;

    // Gain step the device runs with: set by the main ViewModel after a successful RECONFIG,
    // -1 before the first one. Its correction factor is the one applied to the samples.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGainReconfigPending))]
    [NotifyPropertyChangedFor(nameof(AppliedGainCorrection))]
    private int configuredGainIndex = -1;

    [ObservableProperty]
    private bool isVoltDivEntryVisible;

    [ObservableProperty]
    private string voltDivEntryText = "";

    // Not [ObservableProperty]: one hardware-specific factor per gain step, because the error of
    // the analog path differs between the steps. Values stay on the 0.001 grid (ClampGainCorrection).
    private readonly float[] _gainCorrections = new float[GainRangeSteps.Length];

    [ObservableProperty]
    private bool isGainCorrectionEntryVisible;

    [ObservableProperty]
    private string gainCorrectionEntryText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAcActive))]
    [NotifyPropertyChangedFor(nameof(IsDcActive))]
    private CouplingMode coupling = CouplingMode.DC;

    // Not [ObservableProperty]: custom epsilon check to suppress sub-pixel jitter.
    private float _positionOffset;
    private float _offsetSliderValue;

    private int _offsetField;   // -MaxOffsetField..MaxOffsetField, center at _offsetField × OffsetFieldDiv

    // Not [ObservableProperty]: setter applies quantization before storing.
    // Default 0.5 V/div: VREF (2.5 V) fills exactly ±5 divisions (full display).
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

    /// <summary>Poti value sent with RECONFIG for the selected gain step.</summary>
    public ushort GainValue => GainPotiSteps[GainIndex];

    /// <summary>Input range of the selected gain step in volts.</summary>
    public float GainRangeVolts => GainRangeSteps[GainIndex];

    public string GainText => UnitFormat.FormatRangeVolts(GainRangeVolts);

    /// <summary>Input ranges of all gain steps in volts, index = gain step.</summary>
    public static IReadOnlyList<float> GainRanges => GainRangeSteps;

    /// <summary>Gain step with this input range; -1 if there is none.</summary>
    public static int GainIndexOf(float rangeVolts) => Array.IndexOf(GainRangeSteps, rangeVolts);

    /// <summary>Correction factors of all gain steps, index = gain step.</summary>
    public IReadOnlyList<float> GainCorrections => _gainCorrections;

    /// <summary>Correction factor of the selected gain step, edited in the calibration menu.</summary>
    public float GainCorrection => _gainCorrections[GainIndex];

    /// <summary>
    /// Factor of the gain step the device runs with; 1.0 before the first RECONFIG,
    /// because the device's gain is unknown then.
    /// </summary>
    public float AppliedGainCorrection =>
        ConfiguredGainIndex >= 0 ? _gainCorrections[ConfiguredGainIndex] : 1f;

    /// <summary>True when the selected gain differs from the one on the device: RECONFIG is due.</summary>
    public bool IsGainReconfigPending => GainIndex != ConfiguredGainIndex;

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

    public string GainCorrectionText => UnitFormat.FormatFactor(GainCorrection);

    /// <summary>True when the selected gain step has a correction other than ×1.000.</summary>
    public bool IsGainCorrected => GainCorrection != 1f;

    // Active controls are drawn in the channel color. They are collapsed while the channel is
    // hidden, so they need no hidden state of their own.
    public bool IsIncreaseGainActive           => GainIndex < MaxGainIndex;
    public bool IsDecreaseGainActive           => GainIndex > 0;
    public bool IsIncreaseVoltDivActive        => _voltDivVolts < MaxVoltDiv - VoltDivEpsilon;
    public bool IsDecreaseVoltDivActive        => _voltDivVolts > MinVoltDiv + VoltDivEpsilon;
    public bool IsIncreaseGainCorrectionActive => GainCorrection < MaxGainCorrection;
    public bool IsDecreaseGainCorrectionActive => GainCorrection > MinGainCorrection;
    public bool IsAcActive                     => Coupling == CouplingMode.AC;
    public bool IsDcActive                     => Coupling == CouplingMode.DC;

    public ChannelViewModel(int index)
    {
        Index = index;
        DisplayNumber = (index + 1).ToString();
        Array.Fill(_gainCorrections, 1f);
    }

    // -------------------------------------------------------------------------
    // Property change hooks
    // -------------------------------------------------------------------------

    // The open entry belongs to the factor of the previous gain step.
    partial void OnGainIndexChanged(int value) => IsGainCorrectionEntryVisible = false;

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
    private void SetCoupling(CouplingMode mode) => Coupling = mode;

    [RelayCommand]
    private void IncreaseGain()
    {
        if (GainIndex < MaxGainIndex)
            GainIndex++;
    }

    [RelayCommand]
    private void DecreaseGain()
    {
        if (GainIndex > 0)
            GainIndex--;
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
    private void IncreaseGainCorrection()
    {
        IsGainCorrectionEntryVisible = false;
        SetGainCorrection(GainIndex, GainCorrection + GainCorrectionStep);
    }

    [RelayCommand]
    private void DecreaseGainCorrection()
    {
        IsGainCorrectionEntryVisible = false;
        SetGainCorrection(GainIndex, GainCorrection - GainCorrectionStep);
    }

    [RelayCommand]
    private void ShowGainCorrectionEntry()
    {
        // Seed entry without the "×" so it's ready to edit.
        GainCorrectionEntryText      = GainCorrectionText.TrimStart('×');
        IsGainCorrectionEntryVisible = true;
    }

    [RelayCommand]
    private void CommitGainCorrectionEntry()
    {
        float? factor = UnitFormat.ParseFactor(GainCorrectionEntryText);
        if (factor.HasValue)
            SetGainCorrection(GainIndex, factor.Value);
        IsGainCorrectionEntryVisible = false;
    }

    [RelayCommand]
    private void ResetGainCorrection()
    {
        IsGainCorrectionEntryVisible = false;
        SetGainCorrection(GainIndex, 1f);
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Sets the factor of one gain step, clamped with <see cref="ClampGainCorrection"/>.
    /// Raises <see cref="GainCorrections"/>, so the main ViewModel saves the table.
    /// </summary>
    public void SetGainCorrection(int gainIndex, float factor)
    {
        float clamped = ClampGainCorrection(factor);
        if (_gainCorrections[gainIndex] == clamped) return;
        _gainCorrections[gainIndex] = clamped;

        OnPropertyChanged(nameof(GainCorrections));
        if (gainIndex == ConfiguredGainIndex)
            OnPropertyChanged(nameof(AppliedGainCorrection));
        if (gainIndex != GainIndex) return;
        OnPropertyChanged(nameof(GainCorrection));
        OnPropertyChanged(nameof(GainCorrectionText));
        OnPropertyChanged(nameof(IsGainCorrected));
        OnPropertyChanged(nameof(IsIncreaseGainCorrectionActive));
        OnPropertyChanged(nameof(IsDecreaseGainCorrectionActive));
    }

    /// <summary>
    /// Clamps a gain correction to its range and rounds it to three decimals, so repeated
    /// steps do not add up float errors. Non-finite values (e.g. from a broken file) become 1.
    /// </summary>
    public static float ClampGainCorrection(float factor) =>
        float.IsFinite(factor)
            ? Math.Clamp(MathF.Round(factor, GainCorrectionDecimals), MinGainCorrection, MaxGainCorrection)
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
    /// of the current decade (1 mV in [10,100) mV, 10 mV in [0.1,1) V, 0.1 V in [1,2] V).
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
