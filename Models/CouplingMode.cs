namespace ohmscilloscope.Models;

/// <summary>
/// Signal coupling mode. The values are part of the protocol: they go straight into the
/// config packet, two bits per channel.
/// </summary>
public enum CouplingMode
{
    DC = 0,
    AC = 2,
}
