using System.Globalization;

namespace ohmscilloscope.Converters;

/// <summary>
/// Maps a bool to one of two colors set in XAML, e.g. an active button to the accent color:
/// <c>&lt;conv:BoolToColorConverter x:Key="…" TrueColor="{StaticResource Accent}" FalseColor="…"/&gt;</c>.
/// </summary>
public class BoolToColorConverter : IValueConverter
{
    public Color TrueColor { get; set; } = Colors.White;
    public Color FalseColor { get; set; } = Colors.Gray;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? TrueColor : FalseColor;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
