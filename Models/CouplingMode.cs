namespace ohmscilloscope.Models;

/// <summary>
/// Signal coupling mode. Integer values match the ESP firmware's mux_mode_t directly
/// so they can be written straight into the config packet's mux_flags field.
/// The 50 Ω modes (1 and 3) were removed; the firmware rejects them.
/// </summary>
public enum CouplingMode
{
    DC = 0,  // DC coupling, high impedance
    AC = 2,  // AC coupling, high impedance
}
