using System.Globalization;

namespace ohmscilloscope.Converters;

/// <summary>
/// Colors of a slider that can be switched off (see <see cref="SliderColors"/>), for a fixed color
/// set in XAML, e.g. the cursor color. Binds to the on/off flag; ConverterParameter names the part.
/// </summary>
public class BoolToSliderColorConverter : IValueConverter
{
    public Color Color { get; set; } = Colors.White;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        ConverterColor.ForTarget(
            SliderColors.For(parameter as string ?? "", value is true, Color) ?? Color, targetType);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
