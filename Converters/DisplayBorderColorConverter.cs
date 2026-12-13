using System.Globalization;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Converters;

/// <summary>
/// Color of the display border. Binds to the <see cref="AcquisitionDisplayState"/> and the
/// <see cref="DisplayMode"/>: X-Y mode shows no trigger state, so its border stays standard grey
/// and only turns red without a connection.
/// </summary>
public class DisplayBorderColorConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var state = values.Length > 0 && values[0] is AcquisitionDisplayState displayState
            ? displayState
            : AcquisitionDisplayState.NoData;
        bool isXYMode = values.Length > 1 && values[1] is DisplayMode.XY;

        Color color = state switch
        {
            AcquisitionDisplayState.NoData         => AppRes.Color("OscNoConnection"),
            _ when isXYMode                        => AppRes.Color("OscPanelStroke"),
            AcquisitionDisplayState.Stopped        => AppRes.Color("OscPanelStroke"),
            AcquisitionDisplayState.Searching      => AppRes.Color("OscPanelStroke"),
            AcquisitionDisplayState.NoTriggerFound => AppRes.Color("OscNoTrigger"),
            AcquisitionDisplayState.TriggerFound   => AppRes.Color("Valid"),
            _                                      => AppRes.Color("OscNoConnection")
        };

        return ConverterColor.ForTarget(color, targetType);
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
