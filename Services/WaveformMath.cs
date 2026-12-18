using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>
/// Computes the math trace from two channels. Runs on the main thread for each new capture,
/// so it uses a plain loop over spans and writes into a buffer the caller reuses.
/// </summary>
public static class WaveformMath
{
    /// <summary>
    /// Writes A op B for each sample into <paramref name="result"/>, in volts (square volts for
    /// <see cref="MathOperation.Multiply"/>). The inputs are normalised samples (see <see cref="ChannelData.VoltsPerUnit"/>).
    /// </summary>
    /// <param name="result">Needs at least as many entries as the shorter source.</param>
    public static void Compute(MathOperation operation, ReadOnlySpan<float> sourceA,
                               ReadOnlySpan<float> sourceB, Span<float> result)
    {
        const float volts = ChannelData.VoltsPerUnit;

        int count = Math.Min(sourceA.Length, sourceB.Length);
        switch (operation)
        {
            case MathOperation.Add:
                for (int i = 0; i < count; i++)
                    result[i] = (sourceA[i] + sourceB[i]) * volts;
                break;
            case MathOperation.Subtract:
                for (int i = 0; i < count; i++)
                    result[i] = (sourceA[i] - sourceB[i]) * volts;
                break;
            case MathOperation.Multiply:
                for (int i = 0; i < count; i++)
                    result[i] = sourceA[i] * sourceB[i] * (volts * volts);
                break;
        }
    }
}
