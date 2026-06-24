namespace ohmscilloscope.Models;

/// <summary>
/// How the acquired samples are plotted on the display.
/// Distinct from <see cref="AcquisitionMode"/> (Stop/Run/Single) and
/// <see cref="AcquisitionDisplayState"/> — this only affects rendering.
/// </summary>
public enum DisplayMode
{
    /// <summary>Y over Time — standard waveform view (default).</summary>
    YT,

    /// <summary>One channel vs another — classic XY / Lissajous view.</summary>
    XY
}
