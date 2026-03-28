namespace ohmscilloscope.Converters;

/// <summary>
/// Returns colors based on channel visibility state.
/// Binds to IsVisible (bool) and DisplayColor (Color).
/// ConverterParameter: "bg", "text", or "border".
/// </summary>
public class BoolToChannelColorConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not bool isVisible || values[1] is not Color channelColor)
            return targetType == typeof(Brush) ? new SolidColorBrush(Colors.Gray) : Colors.Gray;

        string mode = parameter as string ?? "bg";

        Color result = mode switch
        {
            "bg" => isVisible ? channelColor : Colors.Transparent,
            "text" => isVisible ? Colors.Black : channelColor,
            "border" => isVisible ? channelColor : channelColor.WithAlpha(0.4f),
            _ => channelColor
        };

        return targetType == typeof(Brush) ? new SolidColorBrush(result) : result;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
