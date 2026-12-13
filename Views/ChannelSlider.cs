using Microsoft.Maui.Handlers;

namespace ohmscilloscope.Views;

/// <summary>
/// Slider that can outline its thumb core and its whole track in <see cref="OutlineColor"/>.
/// MAUI sliders have no outline: the platform part (Platforms/Windows/ChannelSlider.Windows.cs)
/// draws it. Platforms without one show the slider without outline.
/// </summary>
public partial class ChannelSlider : Slider
{
    public static readonly BindableProperty OutlineColorProperty = BindableProperty.Create(
        nameof(OutlineColor),
        typeof(Color),
        typeof(ChannelSlider),
        Colors.Transparent);

    /// <summary>Outline of the thumb core and the track; transparent draws none.</summary>
    public Color OutlineColor
    {
        get => (Color)GetValue(OutlineColorProperty);
        set => SetValue(OutlineColorProperty, value);
    }

    /// <summary>
    /// Adds the outline to the slider handler, also after the color mappings so they cannot
    /// paint over it. Call once at startup.
    /// </summary>
    public static void RegisterOutline()
    {
        string[] keys =
        [
            nameof(OutlineColor),
            nameof(ThumbColor),
            nameof(MinimumTrackColor),
            nameof(MaximumTrackColor)
        ];

        foreach (string key in keys)
        {
            SliderHandler.Mapper.AppendToMapping(key, (handler, view) =>
            {
                if (view is ChannelSlider slider)
                    ApplyOutline(handler, slider);
            });
        }
    }

    static partial void ApplyOutline(ISliderHandler handler, ChannelSlider slider);
}
