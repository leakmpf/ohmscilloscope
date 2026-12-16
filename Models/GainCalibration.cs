namespace ohmscilloscope.Models;

/// <summary>
/// Hardware-specific gain correction of this device, stored as JSON in the app data directory.
/// Resistor and potentiometer tolerances make every board read its input a little too high
/// or too low; each channel's samples are multiplied by its factor to correct that.
/// </summary>
public sealed class GainCalibration
{
    /// <summary>Correction factor per channel, index = channel; 1.0 = no correction.</summary>
    public float[] ChannelGainFactors { get; set; } = [];
}
