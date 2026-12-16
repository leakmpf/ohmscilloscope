using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;
using ohmscilloscope.Services;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// The math menu: a trace computed from two channels (A + B, A − B or A × B) with its own
/// scale and position. Unlike the cursors, the trace stays on screen after the menu closes,
/// until it is switched off.
/// </summary>
public partial class MathViewModel : ObservableObject
{
    public const double OffsetMinimumDiv = -DisplaySettings.GridDivisions / 2.0;
    public const double OffsetMaximumDiv = DisplaySettings.GridDivisions / 2.0;

    // Scale per division, 1-2-5: V/div for a sum or difference, V²/div for a product.
    // A sum of two full-scale inputs is ±5 V, a product at most 6.25 V².
    private static readonly float[] ScaleSteps = [0.01f, 0.02f, 0.05f, 0.1f, 0.2f, 0.5f, 1f, 2f, 5f];
    private const int DefaultScaleIndex = 6;   // 1 V/div

    private readonly ChannelData                     _data;
    private readonly DisplaySettings                 _display;
    private readonly IReadOnlyList<ChannelViewModel> _channels;
    private readonly Action                          _redraw;

    // -------------------------------------------------------------------------
    // Bindable state (source-generated properties)
    // -------------------------------------------------------------------------

    [ObservableProperty]
    private bool isEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Expression))]
    [NotifyPropertyChangedFor(nameof(ScaleText))]
    [NotifyPropertyChangedFor(nameof(IsAddActive))]
    [NotifyPropertyChangedFor(nameof(IsSubtractActive))]
    [NotifyPropertyChangedFor(nameof(IsMultiplyActive))]
    private MathOperation operation = MathOperation.Subtract;

    // Any channel can be a source, also a hidden one: a difference is often watched alone.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceA))]
    [NotifyPropertyChangedFor(nameof(Expression))]
    private int sourceAIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceB))]
    [NotifyPropertyChangedFor(nameof(Expression))]
    private int sourceBIndex = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScaleText))]
    [NotifyPropertyChangedFor(nameof(CanIncreaseScale))]
    [NotifyPropertyChangedFor(nameof(CanDecreaseScale))]
    private int scaleIndex = DefaultScaleIndex;

    /// <summary>Vertical position of the math zero line in divisions from the center.</summary>
    [ObservableProperty]
    private float offsetDiv;

    // -------------------------------------------------------------------------
    // Models and derived state
    // -------------------------------------------------------------------------

    public ChannelViewModel SourceA => _channels[SourceAIndex];
    public ChannelViewModel SourceB => _channels[SourceBIndex];

    /// <summary>The formula of the trace, e.g. "CH1 − CH2"; shown in the math color.</summary>
    public string Expression => $"CH{SourceA.DisplayNumber} {OperatorSymbol} CH{SourceB.DisplayNumber}";

    public string ScaleText => Operation == MathOperation.Multiply
        ? UnitFormat.FormatSquareVoltDiv(ScaleSteps[ScaleIndex])
        : UnitFormat.FormatVoltDiv(ScaleSteps[ScaleIndex]);

    public bool IsAddActive      => Operation == MathOperation.Add;
    public bool IsSubtractActive => Operation == MathOperation.Subtract;
    public bool IsMultiplyActive => Operation == MathOperation.Multiply;
    public bool CanIncreaseScale => ScaleIndex < ScaleSteps.Length - 1;
    public bool CanDecreaseScale => ScaleIndex > 0;

    private string OperatorSymbol => Operation switch
    {
        MathOperation.Add      => "+",
        MathOperation.Subtract => "−",
        _                      => "×",
    };

    /// <param name="redraw">Asks the view for a redraw after a setting changed.</param>
    public MathViewModel(ChannelData data, DisplaySettings display,
                         IReadOnlyList<ChannelViewModel> channels, Action redraw)
    {
        _data     = data;
        _display  = display;
        _channels = channels;
        _redraw   = redraw;
        Apply();
    }

    // -------------------------------------------------------------------------
    // Property change hooks (called by the generated setters)
    // -------------------------------------------------------------------------

    partial void OnIsEnabledChanged(bool value)          => RecomputeAndApply();
    partial void OnOperationChanged(MathOperation value) => RecomputeAndApply();
    partial void OnSourceAIndexChanged(int value)        => RecomputeAndApply();
    partial void OnSourceBIndexChanged(int value)        => RecomputeAndApply();
    partial void OnScaleIndexChanged(int value)          => Apply();
    partial void OnOffsetDivChanged(float value)         => Apply();

    // -------------------------------------------------------------------------
    // Commands
    // -------------------------------------------------------------------------

    [RelayCommand]
    private void ToggleEnabled() => IsEnabled = !IsEnabled;

    [RelayCommand]
    private void SetOperation(MathOperation value) => Operation = value;

    [RelayCommand]
    private void CycleSourceA() => SourceAIndex = (SourceAIndex + 1) % _channels.Count;

    [RelayCommand]
    private void CycleSourceB() => SourceBIndex = (SourceBIndex + 1) % _channels.Count;

    [RelayCommand]
    private void IncreaseScale()
    {
        if (CanIncreaseScale)
            ScaleIndex++;
    }

    [RelayCommand]
    private void DecreaseScale()
    {
        if (CanDecreaseScale)
            ScaleIndex--;
    }

    [RelayCommand]
    private void ResetOffset() => OffsetDiv = 0f;

    // -------------------------------------------------------------------------
    // Data loading
    // -------------------------------------------------------------------------

    /// <summary>
    /// Computes the math trace from the current channel samples. The main ViewModel calls it
    /// for each new capture before the redraw. Does nothing while math is off.
    /// </summary>
    public void Recompute()
    {
        if (!IsEnabled)
            return;

        float[] sourceA = _data[SourceAIndex];
        float[] sourceB = _data[SourceBIndex];
        int     count   = Math.Min(sourceA.Length, sourceB.Length);

        // Reuse the buffer: a new array per capture would be megabytes at slow time bases.
        if (_data.MathSamples.Length != count)
            _data.MathSamples = new float[count];

        WaveformMath.Compute(Operation, sourceA, sourceB, _data.MathSamples);
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private void RecomputeAndApply()
    {
        Recompute();
        Apply();
    }

    /// <summary>Hands the settings to the drawable and redraws.</summary>
    private void Apply()
    {
        _display.ShowMath        = IsEnabled;
        _display.MathUnitsPerDiv = ScaleSteps[ScaleIndex];
        _display.MathOffsetDiv   = OffsetDiv;
        _redraw();
    }
}
