namespace ohmscilloscope.Helpers;

/// <summary>
/// Shorthand for accessing application-level resources.
/// </summary>
internal static class AppRes
{
    internal static Color Color(string key) =>
        (Color)Application.Current!.Resources[key];
}
