namespace ohmscilloscope.Converters;

/// <summary>Shared by the color converters: returns the color in the form the bound property expects.</summary>
internal static class ConverterColor
{
    /// <summary>A <see cref="SolidColorBrush"/> for Brush properties (e.g. Border.Stroke), else the color itself.</summary>
    public static object ForTarget(Color color, Type targetType) =>
        targetType == typeof(Brush) ? new SolidColorBrush(color) : color;
}
