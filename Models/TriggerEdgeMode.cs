namespace ohmscilloscope.Models;

/// <summary>
/// Defines the trigger edge mode for oscilloscope synchronization.
/// Determines which signal edge triggers the display update.
/// </summary>
public enum TriggerEdgeMode
{
    /// <summary>Rising edge: signal crosses trigger level from below to above.</summary>
    Rising = 0,

    /// <summary>Falling edge: signal crosses trigger level from above to below.</summary>
    Falling = 1
}
