using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using WinBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WinSlider = Microsoft.UI.Xaml.Controls.Slider;

namespace ohmscilloscope.Views;

/// <summary>
/// Windows: strokes two parts of the WinUI slider template, the thumb's inner circle
/// ("SliderInnerThumb", filled with ThumbColor) and the full-width track ("HorizontalTrackRect").
/// </summary>
public partial class ChannelSlider
{
    private const double ThumbOutlineThickness = 1.5;
    private const double TrackOutlineThickness = 1;

    static partial void ApplyOutline(ISliderHandler handler, ChannelSlider slider)
    {
        if (handler.PlatformView is not WinSlider platformSlider)
            return;

        if (platformSlider.IsLoaded)
        {
            PaintOutline(platformSlider, slider.OutlineColor);
            return;
        }

        // The template parts exist only once the slider is loaded.
        void OnLoaded(object sender, RoutedEventArgs eventArgs)
        {
            platformSlider.Loaded -= OnLoaded;
            PaintOutline(platformSlider, slider.OutlineColor);
        }
        platformSlider.Loaded += OnLoaded;
    }

    private static void PaintOutline(WinSlider platformSlider, Color color)
    {
        bool hasOutline = color.Alpha > 0;
        var  brush      = new WinBrush(color.ToWindowsColor());

        foreach (var shape in Descendants(platformSlider).OfType<Shape>())
        {
            double thickness = shape.Name switch
            {
                "SliderInnerThumb"    => ThumbOutlineThickness,
                "HorizontalTrackRect" => TrackOutlineThickness,
                _                     => -1
            };
            if (thickness < 0)
                continue;

            shape.Stroke          = brush;
            shape.StrokeThickness = hasOutline ? thickness : 0;
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int childIndex = 0; childIndex < count; childIndex++)
        {
            var child = VisualTreeHelper.GetChild(parent, childIndex);
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
