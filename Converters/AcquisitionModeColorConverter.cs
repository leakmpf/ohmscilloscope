using System.Globalization;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Converters;

/// <summary>
/// Background color of the RUN / SINGLE / STOP button for an <see cref="AcquisitionMode"/>.
/// </summary>
public class AcquisitionModeColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            AcquisitionMode.Run    => AppRes.Color("OscRunMode"),
            AcquisitionMode.Single => AppRes.Color("OscSingleMode"),
            _                      => AppRes.Color("OscControlBg")
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
