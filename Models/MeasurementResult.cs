namespace ohmscilloscope.Models;

/// <summary>
/// Automatic measurements of one trace, see <see cref="Services.WaveformMeasurement"/>.
/// Voltages are at the input, like Volt/Div. Time values are null when the trace has no
/// edges to time, e.g. a flat line or less than one period on screen.
/// </summary>
public sealed record MeasurementResult
{
    public double MaximumVolts    { get; init; }
    public double MinimumVolts    { get; init; }
    public double PeakToPeakVolts { get; init; }
    public double MeanVolts       { get; init; }
    public double RmsVolts        { get; init; }

    public double? FrequencyHz          { get; init; }
    public double? PeriodSeconds        { get; init; }
    public double? RiseTimeSeconds      { get; init; }   // 10 % to 90 % of the range
    public double? FallTimeSeconds      { get; init; }   // 90 % to 10 % of the range
    public double? PositiveWidthSeconds { get; init; }   // at the middle level
    public double? NegativeWidthSeconds { get; init; }   // at the middle level
    public double? DutyCyclePercent     { get; init; }   // positive width / period
}
