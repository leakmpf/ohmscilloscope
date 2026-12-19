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
/// the channel's visibility. Hidden: grey thumb and whole track grey, outlined like the hidden badge
/// (see <see cref="SliderColors"/>).</item>
/// <item>"button-bg", "button-text": channel buttons; the flag says whether the button is active.</item>
/// </list>
/// </summary>
public class BoolToChannelColorConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not bool isOn || values[1] is not int channelIndex)
            return ConverterColor.ForTarget(Colors.Gray, targetType);

        Color channelColor = AppRes.ChannelColor(channelIndex);

        string part = parameter as string ?? "bg";
        Color result = SliderColors.For(part, isOn, channelColor) ?? part switch
        {
            "bg"          => isOn ? channelColor : Colors.Transparent,
            "text"        => isOn ? Colors.Black : channelColor,
            "border"      => isOn ? channelColor : channelColor.WithAlpha(SliderColors.OffOutlineAlpha),
            "button-bg"   => isOn ? channelColor : AppRes.Color("OscControlBg"),
            "button-text" => isOn ? Colors.Black : AppRes.Color("OscControlText"),
            _             => channelColor
        };

        return ConverterColor.ForTarget(result, targetType);
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
