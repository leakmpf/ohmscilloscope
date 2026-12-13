namespace ohmscilloscope.Helpers;

/// <summary>
/// Shorthand for accessing application-level resources. View layer only
/// (converters, drawables): ViewModels expose state, never colors.
/// </summary>
internal static class AppRes
{
    internal static Color Color(string key)
    {
        if (Application.Current!.Resources.TryGetValue(key, out object? value) && value is Color color)
            return color;

        throw new KeyNotFoundException($"Resource key '{key}' not found or is not a Color.");
    }

    /// <summary>The trace color of a channel (resources "OscChannel0", "OscChannel1", …).</summary>
    internal static Color ChannelColor(int channelIndex) => Color($"OscChannel{channelIndex}");
}
