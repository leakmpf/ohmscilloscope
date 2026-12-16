using ohmscilloscope.Helpers;
using ohmscilloscope.Models;
using ohmscilloscope.Services;

namespace ohmscilloscope.ViewModels;

/// <summary>
/// The measure menu: automatic measurements of one source channel over the visible trace.
/// Measures only while the menu is open, because at slow time bases the screen holds
/// millions of samples and the measurement runs on the main thread.
/// </summary>
public class MeasureViewModel : ChannelSourceViewModel
{
    private readonly ChannelData _data;
    private bool _isActive;

    private readonly MeasurementReadout _peakToPeak    = new("Vpp");
    private readonly MeasurementReadout _maximum       = new("Max");
    private readonly MeasurementReadout _minimum       = new("Min");
    private readonly MeasurementReadout _mean          = new("Mean");
    private readonly MeasurementReadout _rms           = new("RMS");
    private readonly MeasurementReadout _frequency     = new("Frequency");
    private readonly MeasurementReadout _period        = new("Period");
    private readonly MeasurementReadout _riseTime      = new("Rise time");
    private readonly MeasurementReadout _fallTime      = new("Fall time");
    private readonly MeasurementReadout _positiveWidth = new("+Width");
    private readonly MeasurementReadout _negativeWidth = new("−Width");
    private readonly MeasurementReadout _dutyCycle     = new("Duty cycle");

    public MeasureViewModel(ChannelData data, DisplaySettings display, IReadOnlyList<ChannelViewModel> channels)
        : base(display, channels)
    {
        _data = data;

        VoltageReadouts = [_peakToPeak, _maximum, _minimum, _mean, _rms];
        TimeReadouts    = [_frequency, _period, _riseTime, _fallTime, _positiveWidth, _negativeWidth, _dutyCycle];
    }

    public MeasurementReadout[] VoltageReadouts { get; }
    public MeasurementReadout[] TimeReadouts { get; }

    /// <summary>Set by the main ViewModel while the measure menu is shown.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            Refresh();
        }
    }

    protected override void OnSourceChanged() => Refresh();

    /// <summary>
    /// Measures again. Called by the main ViewModel for every new capture and whenever the
    /// visible part of the trace changes (time base, H-Pos, display mode, visibility).
    /// </summary>
    public void Refresh()
    {
        if (!_isActive)
            return;

        MeasurementResult? result = MeasureVisibleTrace();

        ShowValue(_peakToPeak,    result?.PeakToPeakVolts,      "V");
        ShowValue(_maximum,       result?.MaximumVolts,         "V");
        ShowValue(_minimum,       result?.MinimumVolts,         "V");
        ShowValue(_mean,          result?.MeanVolts,            "V");
        ShowValue(_rms,           result?.RmsVolts,             "V");
        ShowValue(_frequency,     result?.FrequencyHz,          "Hz");
        ShowValue(_period,        result?.PeriodSeconds,        "s");
        ShowValue(_riseTime,      result?.RiseTimeSeconds,      "s");
        ShowValue(_fallTime,      result?.FallTimeSeconds,      "s");
        ShowValue(_positiveWidth, result?.PositiveWidthSeconds, "s");
        ShowValue(_negativeWidth, result?.NegativeWidthSeconds, "s");

        _dutyCycle.ValueText = result?.DutyCyclePercent is double percent
            ? UnitFormat.FormatPercent(percent)
            : UnitFormat.NoValue;
    }

    /// <summary>Null in X-Y mode, for a hidden source and without data.</summary>
    private MeasurementResult? MeasureVisibleTrace()
    {
        int channelIndex = ChannelIndex;
        if (Display.Mode != DisplayMode.YT || !Display.ChannelVisible[channelIndex])
            return null;

        float[] samples = _data[channelIndex];
        var (start, count) = DisplayWindow.Visible(samples.Length, _data.RateHz, Display);
        return count == 0 ? null : WaveformMeasurement.Measure(samples.AsSpan(start, count), _data.RateHz);
    }

    private static void ShowValue(MeasurementReadout readout, double? value, string unit) =>
        readout.ValueText = value is double number ? UnitFormat.FormatSi(number, unit) : UnitFormat.NoValue;
}
