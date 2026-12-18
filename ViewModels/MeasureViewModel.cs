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
    /// <summary>Captures in the Vpp average: noise on Vpp shrinks by √32 ≈ 5.7.</summary>
    public const int PeakToPeakAverageCount = 32;

    // One more digit than the other readouts: the average is meant for calibrating to 0.1 %.
    private const int PeakToPeakAverageDigits = 4;

    private readonly ChannelData _data;
    private bool _isActive;
    private bool _hasNewCapture;   // set per capture, so redraws of one capture count once

    // Vpp of the last captures, a ring buffer; the average restarts when what is measured changes.
    private readonly double[] _peakToPeakHistory = new double[PeakToPeakAverageCount];
    private int _peakToPeakCount;
    private int _peakToPeakNext;
    private (int Channel, int Count, int RateHz) _peakToPeakSource;

    private readonly MeasurementReadout _peakToPeak    = new("Vpp");
    private readonly MeasurementReadout _peakToPeakAvg = new("Vpp avg");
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

        VoltageReadouts = [_peakToPeak, _peakToPeakAvg, _maximum, _minimum, _mean, _rms];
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
            ResetPeakToPeakAverage();   // captures shown while the menu was closed were not measured
            Refresh();
        }
    }

    protected override void OnSourceChanged() => Refresh();

    /// <summary>
    /// Called by the main ViewModel when a new capture is loaded, before it redraws: the next
    /// <see cref="Refresh"/> adds its Vpp to the average. Other refreshes only show it.
    /// </summary>
    public void NotifyNewCapture() => _hasNewCapture = true;

    /// <summary>
    /// Measures again. Called by the main ViewModel for every new capture and whenever the
    /// visible part of the trace changes (time base, H-Pos, display mode, visibility).
    /// </summary>
    public void Refresh()
    {
        bool hasNewCapture = _hasNewCapture;
        _hasNewCapture = false;
        if (!_isActive)
            return;

        MeasurementResult? result = MeasureVisibleTrace(out var source);
        UpdatePeakToPeakAverage(result?.PeakToPeakVolts, source, hasNewCapture);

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

    /// <summary>
    /// Null in X-Y mode, for a hidden source and without data. <paramref name="source"/> says
    /// what was measured: channel, visible samples and sample rate.
    /// </summary>
    private MeasurementResult? MeasureVisibleTrace(out (int Channel, int Count, int RateHz) source)
    {
        int channelIndex = ChannelIndex;
        source = (channelIndex, 0, _data.RateHz);
        if (Display.Mode != DisplayMode.YT || !Display.ChannelVisible[channelIndex])
            return null;

        float[] samples = _data[channelIndex];
        var (start, count) = DisplayWindow.Visible(samples.Length, _data.RateHz, Display);
        source = (channelIndex, count, _data.RateHz);
        return count == 0 ? null : WaveformMeasurement.Measure(samples.AsSpan(start, count), _data.RateHz);
    }

    /// <summary>
    /// Adds the Vpp of a new capture to the average and shows it, e.g. "2.013V" or, while it
    /// fills, "2.013V (12/32)". Another channel, time base or sample rate starts it again; the
    /// start of the visible part is left out, because it moves with the trigger point.
    /// </summary>
    private void UpdatePeakToPeakAverage(double? peakToPeak, (int Channel, int Count, int RateHz) source, bool hasNewCapture)
    {
        if (peakToPeak is null || source != _peakToPeakSource)
        {
            ResetPeakToPeakAverage();
            _peakToPeakSource = source;
        }

        if (hasNewCapture && peakToPeak is double newValue && double.IsFinite(newValue))
        {
            _peakToPeakHistory[_peakToPeakNext] = newValue;
            _peakToPeakNext  = (_peakToPeakNext + 1) % PeakToPeakAverageCount;
            _peakToPeakCount = Math.Min(_peakToPeakCount + 1, PeakToPeakAverageCount);
        }

        if (_peakToPeakCount == 0)
        {
            _peakToPeakAvg.ValueText = UnitFormat.NoValue;
            return;
        }

        double sum = 0;
        for (int i = 0; i < _peakToPeakCount; i++)
            sum += _peakToPeakHistory[i];   // the filled part: slots 0 .. count-1 until it wraps
        string text = UnitFormat.FormatSi(sum / _peakToPeakCount, "V", PeakToPeakAverageDigits);
        _peakToPeakAvg.ValueText = _peakToPeakCount < PeakToPeakAverageCount
            ? $"{text} ({_peakToPeakCount}/{PeakToPeakAverageCount})"
            : text;
    }

    private void ResetPeakToPeakAverage()
    {
        _peakToPeakCount = 0;
        _peakToPeakNext  = 0;
    }

    private static void ShowValue(MeasurementReadout readout, double? value, string unit) =>
        readout.ValueText = value is double number ? UnitFormat.FormatSi(number, unit) : UnitFormat.NoValue;
}
