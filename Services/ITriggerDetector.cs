namespace ohmscilloscope.Services;

/// <summary>
/// Interface for trigger edge detection strategies.
/// Allows pluggable detection algorithms for different trigger types (rising, falling, etc.).
/// </summary>
public interface ITriggerDetector
{
    /// <summary>
    /// Finds an edge in the current sample buffer that matches this detector's criterion.
    /// </summary>
    /// <param name="currentSamples">The current frame's processed samples on the trigger channel.</param>
    /// <param name="previousSamples">The previous frame's processed samples (may be empty on first call).</param>
    /// <param name="triggerLevel">The threshold value to detect edges against.</param>
    /// <returns>The index in currentSamples where the edge occurs, or -1 if no edge found.</returns>
    int FindEdge(float[] currentSamples, float[] previousSamples, float triggerLevel);
}
