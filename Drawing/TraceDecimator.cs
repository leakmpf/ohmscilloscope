namespace ohmscilloscope.Drawing;

/// <summary>
/// Reduces a trace to what the screen can show. Every path point is a native call on
/// Android, so drawing one point per sample does not scale with Time/Div.
/// </summary>
public static class TraceDecimator
{
    /// <summary>
    /// Splits the samples into <paramref name="columns"/> equal parts and selects the minimum
    /// and maximum of each, so peaks and glitches stay visible.
    /// </summary>
    /// <param name="indices">Receives the selected indices in ascending order; needs 2 × columns entries.</param>
    /// <returns>The number of selected indices.</returns>
    public static int SelectMinMax(ReadOnlySpan<float> samples, int columns, Span<int> indices)
    {
        int count = 0;
        for (int column = 0; column < columns; column++)
        {
            int start = (int)((long)column * samples.Length / columns);
            int end   = (int)((long)(column + 1) * samples.Length / columns);
            if (start >= end)
                continue;

            int   minIndex = start, maxIndex = start;
            float min = samples[start], max = min;
            for (int i = start + 1; i < end; i++)
            {
                float value = samples[i];
                if (value < min)      { min = value; minIndex = i; }
                else if (value > max) { max = value; maxIndex = i; }
            }

            indices[count++] = Math.Min(minIndex, maxIndex);
            if (minIndex != maxIndex)
                indices[count++] = Math.Max(minIndex, maxIndex);
        }
        return count;
    }
}
