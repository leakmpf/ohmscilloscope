using ohmscilloscope.Helpers;
using System.Globalization;

namespace ohmscilloscope.Converters;

public class TriggerStateColorConverter : IMultiValueConverter
{
    public object Convert(
        object[] values,
        Type targetType,
        object parameter,
        CultureInfo culture)
    {
        if (values.Length < 2)
            return Colors.Gray;

        bool isLive =
            values[0] is bool live && live;

        bool isTriggered =
            values[1] is bool triggered && triggered;

        // No Live Data
        if (!isLive)
            return AppRes.Color("Accent");

        // Live, but Trigger out of range
        if (!isTriggered)
            return AppRes.Color("OscPanelStroke");

        // Live + Triggered
        return AppRes.Color("Valid");
    }

    public object[] ConvertBack(
        object value,
        Type[] targetTypes,
        object parameter,
        CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
