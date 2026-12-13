using System.Globalization;

namespace ohmscilloscope.Converters;

/// <summary>
/// Negates a bool, e.g. to show a label while its tap-to-edit Entry is hidden.
/// </summary>
public class InvertedBoolConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool boolValue ? !boolValue : false;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool boolValue ? !boolValue : false;
}
