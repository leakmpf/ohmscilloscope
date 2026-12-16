namespace ohmscilloscope.Models;

/// <summary>
/// Hardware-specific gain correction of this device, stored as JSON in the app data directory.
/// Resistor and potentiometer tolerances make every board read its input a little too high
/// or too low, and the error differs between the gain steps of the analog path. So each
/// channel has one factor per gain step; the samples are multiplied by the factor of the
/// step the device runs with.
/// </summary>
public sealed class GainCalibration
{
    /// <summary>One entry per channel, index = channel.</summary>
    public List<ChannelGainCalibration> Channels { get; set; } = [];
}

/// <summary>The correction factors of one channel.</summary>
public sealed class ChannelGainCalibration
{
    /// <summary>One entry per gain step. Steps without an entry use 1.0.</summary>
    public List<GainStepCalibration> Steps { get; set; } = [];
}

/// <summary>
/// The correction factor of one gain step. The step is named by its input range, not by its
/// poti value: several ranges share a poti value, and the file must not depend on the order
/// of the steps.
/// </summary>
public sealed class GainStepCalibration
{
    /// <summary>Input range of the gain step in volts, e.g. 24.</summary>
    public float RangeVolts { get; set; }

    /// <summary>Correction factor; 1.0 = no correction.</summary>
    public float Factor { get; set; } = 1f;
}
