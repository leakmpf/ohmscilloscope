using System.Globalization;

namespace ohmscilloscope.Helpers;

/// <summary>
/// Formats and parses the time and voltage values the user sees and types.
/// Labels use the invariant culture, so they round-trip through the parsers on any system;
/// the parsers also accept ',' as decimal separator (comma-decimal keyboards and numpads).
/// </summary>
public static class UnitFormat
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>Time/Div label, e.g. "250µs/div", "10ms/div", "1.5ms/div", "1s/div".</summary>
    public static string FormatTimeDiv(float seconds)
    {
        if (seconds < 1e-3f)
        {
            int microseconds = Math.Max(1, (int)MathF.Round(seconds * 1_000_000f));
            return $"{microseconds}µs/div";
        }
        if (seconds < 1f)
        {
            // Integer for clean values, one decimal otherwise (e.g. 1.5ms/div).
            float milliseconds = seconds * 1_000f;
            return MathF.Abs(milliseconds - MathF.Round(milliseconds)) < 0.05f
                ? $"{(int)MathF.Round(milliseconds)}ms/div"
                : $"{milliseconds.ToString("0.0", Invariant)}ms/div";
        }
        return $"{seconds.ToString("0.#", Invariant)}s/div";
    }

    /// <summary>
    /// Holdoff label: "Off", or the time with up to two decimals ("14.35ms"), because the
    /// usable holdoff window can be narrow.
    /// </summary>
    public static string FormatHoldoff(float seconds)
    {
        if (seconds <= 0f)   return "Off";
        if (seconds < 1e-3f) return $"{(seconds * 1_000_000f).ToString("0.#", Invariant)}µs";
        if (seconds < 1f)    return $"{(seconds * 1_000f).ToString("0.##", Invariant)}ms";
        return $"{seconds.ToString("0.##", Invariant)}s";
    }

    /// <summary>Volt/Div label, e.g. "20mV/div", "500mV/div", "1V/div", "1.5V/div".</summary>
    public static string FormatVoltDiv(float volts)
    {
        if (volts < 1f)
            return $"{(int)MathF.Round(volts * 1000f)}mV/div";

        return MathF.Abs(volts - MathF.Round(volts)) < 0.005f
            ? $"{(int)MathF.Round(volts)}V/div"
            : $"{volts.ToString("0.0", Invariant)}V/div";
    }

    /// <summary>
    /// Parses a typed time like "100ms", "0,5 s", "500us", "250µs/div" or "2".
    /// Plain numbers are seconds. Returns null on parse failure; the caller clamps.
    /// </summary>
    public static float? ParseSeconds(string? text)
    {
        string normalized = Normalize(text);

        float multiplier = 1f;
        if (normalized.EndsWith("µs") || normalized.EndsWith("μs") || normalized.EndsWith("us"))
        {
            multiplier = 1e-6f;
            normalized = normalized[..^2];
        }
        else if (normalized.EndsWith("ms"))
        {
            multiplier = 1e-3f;
            normalized = normalized[..^2];
        }
        else if (normalized.EndsWith('s'))
        {
            normalized = normalized[..^1];
        }

        return TryParseNumber(normalized, out float value) ? value * multiplier : null;
    }

    /// <summary>
    /// Parses a typed voltage like "500mV", "0,5 V", "1.5V/div" or "2".
    /// Plain numbers are volts. Returns null on parse failure; the caller clamps.
    /// </summary>
    public static float? ParseVolts(string? text)
    {
        string normalized = Normalize(text);

        float multiplier = 1f;
        if (normalized.EndsWith("mv"))
        {
            multiplier = 1e-3f;
            normalized = normalized[..^2];
        }
        else if (normalized.EndsWith('v'))
        {
            normalized = normalized[..^1];
        }

        return TryParseNumber(normalized, out float value) ? value * multiplier : null;
    }

    private static string Normalize(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? ""
            : text.Trim().ToLowerInvariant().Replace(" ", "").Replace("/div", "").Replace(',', '.');

    private static bool TryParseNumber(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, Invariant, out value);
}
