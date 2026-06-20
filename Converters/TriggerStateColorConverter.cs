using ohmscilloscope.Helpers;
using ohmscilloscope.Models;
using System.Globalization;

namespace ohmscilloscope.Converters;

public class TriggerStateColorConverter : IValueConverter
{
    public object Convert(
        object value,
        Type targetType,
        object parameter,
        CultureInfo culture)
    {
        if (value is not AcquisitionDisplayState state)
            return AppRes.Color("Accent");

        return state switch
        {
            AcquisitionDisplayState.NoData         => AppRes.Color("Accent"),
            AcquisitionDisplayState.Searching      => AppRes.Color("OscPanelStroke"),
            AcquisitionDisplayState.NoTriggerFound => AppRes.Color("OscNoTrigger"),
            AcquisitionDisplayState.TriggerFound   => AppRes.Color("Valid"),
            _                                      => AppRes.Color("Accent")
        };
    }

    public object ConvertBack(
        object value,
        Type targetType,
        object parameter,
        CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
