using System.Globalization;

namespace ohmscilloscope.Helpers;

/// <summary>
/// Formats and parses the time and voltage values the user sees and types.
/// Labels use the invariant culture, so they round-trip through the parsers on any system;
/// the parsers also accept ',' as decimal separator (comma-decimal keyboards and numpads).
/// </summary>
public static class UnitFormat
{
    /// <summary>Shown when a readout has no value, e.g. a frequency without a full period.</summary>
    public const string NoValue = "—";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // Readouts: three significant digits; values below one nano-unit are rounding noise.
    private const int    SignificantDigits   = 3;
    private const int    MaxRoundingDecimals = 15;   // limit of Math.Round
    private const double SmallestReadout     = 1e-9;

    /// <summary>
    /// A readout with SI prefix and three significant digits, e.g. "-2.50ms", "1.25kHz", "350mV".
    /// Cursor and measurement values span many decades, so the prefix follows the value.
    /// <paramref name="significantDigits"/> gives averaged values one more, e.g. "2.013V".
    /// </summary>
    public static string FormatSi(double value, string unit, int significantDigits = SignificantDigits)
    {
        if (!double.IsFinite(value))
            return NoValue;
        if (Math.Abs(value) < SmallestReadout)
            return $"0{unit}";

        // Round to three significant digits first, so 999.96 shows as "1.00k" and not "1000".
        int    decimals = significantDigits - 1 - (int)Math.Floor(Math.Log10(Math.Abs(value)));
        double rounded  = decimals >= 0 ? Math.Round(value, Math.Min(decimals, MaxRoundingDecimals)) : value;

        (double scale, string prefix) = Math.Abs(rounded) switch
        {
            >= 1e6  => (1e-6, "M"),
            >= 1e3  => (1e-3, "k"),
            >= 1    => (1.0,  ""),
            >= 1e-3 => (1e3,  "m"),
            >= 1e-6 => (1e6,  "µ"),
            _       => (1e9,  "n")
        };

        double scaled        = rounded * scale;
        int    integerDigits = Math.Abs(scaled) >= 100 ? 3 : Math.Abs(scaled) >= 10 ? 2 : 1;
        int    fraction      = Math.Max(0, significantDigits - integerDigits);
        string format        = fraction == 0 ? "0" : "0." + new string('0', fraction);
        return $"{scaled.ToString(format, Invariant)}{prefix}{unit}";
    }

    /// <summary>A percentage with one decimal, e.g. "33.3%".</summary>
    public static string FormatPercent(double percent) =>
        double.IsFinite(percent) ? $"{percent.ToString("0.0", Invariant)}%" : NoValue;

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
    /// Scale of a product trace, e.g. "0.5V²/div". No SI prefix: "500mV²" would read as (mV)².
    /// </summary>
    public static string FormatSquareVoltDiv(float squareVolts) =>
        $"{squareVolts.ToString("0.##", Invariant)}V²/div";

    /// <summary>Input range of a gain step, e.g. "1V", "24V".</summary>
    public static string FormatRangeVolts(float volts) => $"{volts.ToString("0.#", Invariant)}V";

    /// <summary>Gain correction factor with three decimals, e.g. "×1.000", "×0.985".</summary>
    public static string FormatFactor(float factor) => $"×{factor.ToString("0.000", Invariant)}";

    /// <summary>
    /// Parses a typed factor like "1.05", "0,985", "×1.02" or "x1.02".
    /// Returns null on parse failure; the caller clamps.
    /// </summary>
    public static float? ParseFactor(string? text)
    {
        string normalized = Normalize(text).TrimStart('×', 'x', '*');
        return TryParseNumber(normalized, out float value) ? value : null;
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
