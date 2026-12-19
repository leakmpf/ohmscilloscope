using ohmscilloscope.Helpers;

namespace ohmscilloscope.Converters;

/// <summary>
/// The colors of a slider that can be switched off, from its own color. Shared by the channel
/// sliders and the cursor and math sliders, so all switched-off sliders look the same.
/// Parts: "slider-thumb", "slider-value" (track left of the thumb), "slider-track", "slider-outline".
/// </summary>
public static class SliderColors
{
    /// <summary>Outline of a switched-off slider, and of a hidden channel's badge.</summary>
    public const float OffOutlineAlpha = 0.4f;

    /// <summary>Color of one slider part; null for an unknown part.</summary>
    public static Color? For(string part, bool isOn, Color color) => part switch
    {
        "slider-thumb"   => isOn ? color : AppRes.Color("OscControlBg"),
        "slider-value"   => isOn ? color : Colors.Transparent,   // off: the grey track shows through
        "slider-track"   => isOn ? AppRes.Color("OscSliderTrackOff") : AppRes.Color("OscControlBg"),
        "slider-outline" => isOn ? Colors.Transparent : color.WithAlpha(OffOutlineAlpha),
        _                => null
    };
}
