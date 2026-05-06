using System.Globalization;
using Microsoft.Maui.Controls;
using ohmscilloscope.Helpers;

namespace ohmscilloscope.Converters
{
    /// <summary>
    /// Converts a boolean value to a color.
    /// True = Green (live data), False = Red (no data).
    /// </summary>
    public class BoolToColorConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo? culture)
        {
            if (value is bool isLive)
            {
                return isLive ? AppRes.Color("OscPanelStroke") : AppRes.Color("Accent");
            }
            return AppRes.Color("Accent");
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo? culture)
        {
            throw new NotImplementedException();
        }
    }
}

