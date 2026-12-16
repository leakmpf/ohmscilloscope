using Microsoft.Maui.Handlers;

namespace ohmscilloscope.Views;

/// <summary>
/// Slider that can outline its thumb core and its whole track in <see cref="OutlineColor"/>.
/// Used for every slider that can be switched off (channel position, cursors, math): while off it
/// is grey with a thin outline in its own color, like a hidden channel's badge.
/// MAUI sliders have no outline: the platform part (Platforms/Windows/OutlinedSlider.Windows.cs)
/// draws it. Platforms without one show the slider without outline.
/// </summary>
public partial class OutlinedSlider : Slider
{
    public static readonly BindableProperty OutlineColorProperty = BindableProperty.Create(
        nameof(OutlineColor),
        typeof(Color),
        typeof(OutlinedSlider),
        Colors.Transparent);

    public static readonly BindableProperty IsOnProperty = BindableProperty.Create(
        nameof(IsOn),
        typeof(bool),
        typeof(OutlinedSlider),
        true);

    /// <summary>
    /// Whether the thing the slider moves is switched on (e.g. a cursor is shown). Only for the
    /// colors: styles bind ThumbColor, track colors and OutlineColor to it. The slider stays
    /// usable while off, unlike IsEnabled, whose WinUI state would paint over these colors.
    /// </summary>
    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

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
                if (view is OutlinedSlider slider)
                    ApplyOutline(handler, slider);
            });
        }
    }

    static partial void ApplyOutline(ISliderHandler handler, OutlinedSlider slider);
}
