using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>
/// Automatic measurements of one trace, like the measure menu of a bench scope.
/// Stateless. Runs on the main thread over the visible part of a capture, so it uses
/// plain loops and allocates nothing but the result.
/// </summary>
public static class WaveformMeasurement
{
    // Edges are counted with a hysteresis around the middle level: noise on a slow edge
    // would otherwise count as several edges and spoil frequency and widths.
    private const float HysteresisFraction = 0.1f;   // of the peak-to-peak value, on each side

    // Rise and fall time between 10 % and 90 % of the range, the usual definition.
    private const float LowReferenceFraction  = 0.1f;
    private const float HighReferenceFraction = 0.9f;

    // Below this peak-to-peak value the trace counts as flat: noise only, no edges to time.
    private const float MinEdgePeakToPeak = 16f / 8192f;   // about 5 mV: 16 LSB of the 14-bit ADC on the 2.5 V range

    private const double PercentFactor = 100.0;

    /// <summary>Measures normalised samples (±1.0 = ±VRef at the input). Null when there are no samples.</summary>
    public static MeasurementResult? Measure(ReadOnlySpan<float> samples, int sampleRateHz)
    {
        if (samples.Length == 0 || sampleRateHz <= 0)
            return null;

        float  minimum      = samples[0];
        float  maximum      = samples[0];
        double sum          = 0;
        double sumOfSquares = 0;
        foreach (float sample in samples)
        {
            if (sample < minimum) minimum = sample;
            if (sample > maximum) maximum = sample;
            sum          += sample;
            sumOfSquares += (double)sample * sample;
        }

        double volts      = ChannelData.ReferenceVolts;
        float  peakToPeak = maximum - minimum;
        var result = new MeasurementResult
        {
            MaximumVolts    = maximum * volts,
            MinimumVolts    = minimum * volts,
            PeakToPeakVolts = peakToPeak * volts,
            MeanVolts       = sum / samples.Length * volts,
            RmsVolts        = Math.Sqrt(sumOfSquares / samples.Length) * volts
        };

        if (peakToPeak < MinEdgePeakToPeak)
            return result;

        double samplePeriod = 1.0 / sampleRateHz;
        var    edges        = FindEdges(samples, minimum + peakToPeak / 2, peakToPeak * HysteresisFraction);
        var    transitions  = FindTransitions(samples,
                                              minimum + peakToPeak * LowReferenceFraction,
                                              minimum + peakToPeak * HighReferenceFraction);

        double? period = edges.RisingCount >= 2
            ? (edges.LastRising - edges.FirstRising) / (edges.RisingCount - 1) * samplePeriod
            : null;
        double? positiveWidth = Average(edges.PositiveWidthSum, edges.PositiveWidthCount) * samplePeriod;
        double? negativeWidth = Average(edges.NegativeWidthSum, edges.NegativeWidthCount) * samplePeriod;

        return result with
        {
            PeriodSeconds        = period,
            FrequencyHz          = 1 / period,
            PositiveWidthSeconds = positiveWidth,
            NegativeWidthSeconds = negativeWidth,
            DutyCyclePercent     = positiveWidth / period * PercentFactor,
            RiseTimeSeconds      = Average(transitions.RiseSum, transitions.RiseCount) * samplePeriod,
            FallTimeSeconds      = Average(transitions.FallSum, transitions.FallCount) * samplePeriod
        };
    }

    // -------------------------------------------------------------------------
    // Edge search; positions are in samples, interpolated between two samples
    // -------------------------------------------------------------------------

    private struct EdgeStatistics
    {
        public int    RisingCount;
        public double FirstRising;
        public double LastRising;
        public double PositiveWidthSum;
        public int    PositiveWidthCount;
        public double NegativeWidthSum;
        public int    NegativeWidthCount;
    }

    private struct TransitionStatistics
    {
        public double RiseSum;
        public int    RiseCount;
        public double FallSum;
        public int    FallCount;
    }

    /// <summary>
    /// Crossings of the middle level. A crossing counts once the trace has gone past the
    /// hysteresis band on the other side; its position is where it crossed the middle.
    /// </summary>
    private static EdgeStatistics FindEdges(ReadOnlySpan<float> samples, float middle, float hysteresis)
    {
        var   statistics    = new EdgeStatistics();
        float low           = middle - hysteresis;
        float high          = middle + hysteresis;
        int   state         = 0;    // -1 below the band, +1 above, 0 not settled yet
        int   lastAtOrBelow = -1;   // last sample at or below the middle
        int   lastAbove     = -1;   // last sample above the middle
        double lastRising   = double.NaN;
        double lastFalling  = double.NaN;

        for (int i = 0; i < samples.Length; i++)
        {
            float sample = samples[i];
            if (sample <= middle)
                lastAtOrBelow = i;
            else
                lastAbove = i;

            if (state != 1 && sample >= high)
            {
                if (state == -1)
                {
                    double rising = Crossing(samples, lastAtOrBelow, middle);
                    if (statistics.RisingCount == 0)
                        statistics.FirstRising = rising;
                    statistics.LastRising = rising;
                    statistics.RisingCount++;

                    if (!double.IsNaN(lastFalling))
                    {
                        statistics.NegativeWidthSum += rising - lastFalling;
                        statistics.NegativeWidthCount++;
                    }
                    lastRising = rising;
                }
                state = 1;
            }
            else if (state != -1 && sample <= low)
            {
                if (state == 1)
                {
                    double falling = Crossing(samples, lastAbove, middle);
                    if (!double.IsNaN(lastRising))
                    {
                        statistics.PositiveWidthSum += falling - lastRising;
                        statistics.PositiveWidthCount++;
                    }
                    lastFalling = falling;
                }
                state = -1;
            }
        }
        return statistics;
    }

    /// <summary>Times from the low to the high reference level and back, over all complete edges.</summary>
    private static TransitionStatistics FindTransitions(ReadOnlySpan<float> samples, float lowLevel, float highLevel)
    {
        var  statistics        = new TransitionStatistics();
        int  lastAtOrBelowLow  = -1;
        int  lastAtOrAboveHigh = -1;
        bool comesFromLow      = false;
        bool comesFromHigh     = false;

        for (int i = 0; i < samples.Length; i++)
        {
            float sample = samples[i];
            if (sample <= lowLevel)
            {
                if (comesFromHigh)
                {
                    statistics.FallSum += Crossing(samples, i - 1, lowLevel)
                                        - Crossing(samples, lastAtOrAboveHigh, highLevel);
                    statistics.FallCount++;
                    comesFromHigh = false;
                }
                lastAtOrBelowLow = i;
                comesFromLow     = true;
            }
            else if (sample >= highLevel)
            {
                if (comesFromLow)
                {
                    statistics.RiseSum += Crossing(samples, i - 1, highLevel)
                                        - Crossing(samples, lastAtOrBelowLow, lowLevel);
                    statistics.RiseCount++;
                    comesFromLow = false;
                }
                lastAtOrAboveHigh = i;
                comesFromHigh     = true;
            }
        }
        return statistics;
    }

    /// <summary>Position where the trace crosses <paramref name="level"/> between sample index and index + 1.</summary>
    private static double Crossing(ReadOnlySpan<float> samples, int index, float level)
    {
        float before = samples[index];
        float after  = samples[index + 1];
        return after == before ? index : index + (level - before) / (after - before);
    }

    private static double? Average(double sum, int count) => count > 0 ? sum / count : null;
}
