namespace ohmscilloscope.Services;

/// <summary>
/// Interface for trigger edge detection strategies.
/// Allows pluggable detection algorithms for different trigger types (rising, falling, etc.).
/// Implementations are stateless, so one instance can be shared between threads.
/// </summary>
public interface ITriggerDetector
{
    /// <summary>
    /// Finds the first edge in a block of samples that matches this detector's criterion.
    /// </summary>
    /// <param name="samples">A contiguous block of samples on the trigger channel.</param>
    /// <param name="previous">The sample directly before <paramref name="samples"/>.</param>
    /// <param name="triggerLevel">The threshold value to detect edges against.</param>
    /// <returns>The index of the first sample past the threshold, or -1 if no edge was found.</returns>
    int FindEdge(ReadOnlySpan<float> samples, float previous, float triggerLevel);
}
