using System.Globalization;
using ohmscilloscope.Helpers;

namespace ohmscilloscope.Converters;

/// <summary>
/// Picks a color from a channel's trace color and a state flag.
/// Binds to a bool (e.g. IsVisible, IsAcActive) and the channel Index (int).
/// ConverterParameter:
/// <list type="bullet">
/// <item>"bg", "text", "border": channel badge; the flag is the channel's visibility.</item>
/// <item>"slider-thumb", "slider-value", "slider-track", "slider-outline": channel sliders; the flag is
/// the channel's visibility. Hidden: grey thumb and whole track grey, outlined like the hidden badge.</item>
/// <item>"button-bg", "button-text": channel buttons; the flag says whether the button is active.</item>
/// </list>
/// </summary>
public class BoolToChannelColorConverter : IMultiValueConverter
{
    // Outline of a hidden channel's badge and sliders
    private const float HiddenOutlineAlpha = 0.4f;

    public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not bool isOn || values[1] is not int channelIndex)
            return ConverterColor.ForTarget(Colors.Gray, targetType);

        Color channelColor = AppRes.ChannelColor(channelIndex);

        Color result = (parameter as string ?? "bg") switch
        {
            "bg"             => isOn ? channelColor : Colors.Transparent,
            "text"           => isOn ? Colors.Black : channelColor,
            "border"         => isOn ? channelColor : channelColor.WithAlpha(HiddenOutlineAlpha),
            "slider-thumb"   => isOn ? channelColor : AppRes.Color("OscControlBg"),
            "slider-value"   => isOn ? channelColor : Colors.Transparent,   // hidden: the grey track shows through
            "slider-track"   => isOn ? AppRes.Color("OscSliderTrackOff") : AppRes.Color("OscControlBg"),
            "slider-outline" => isOn ? Colors.Transparent : channelColor.WithAlpha(HiddenOutlineAlpha),
            "button-bg"      => isOn ? channelColor : AppRes.Color("OscControlBg"),
            "button-text"    => isOn ? Colors.Black : AppRes.Color("OscControlText"),
            _                => channelColor
        };

        return ConverterColor.ForTarget(result, targetType);
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
