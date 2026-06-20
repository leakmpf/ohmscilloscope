namespace ohmscilloscope.Models;

/// <summary>
/// Signal coupling mode. Integer values match the ESP firmware's mux_mode_t directly
/// so they can be written straight into the config packet's mux_flags field.
/// </summary>
public enum CouplingMode
{
    DC    = 0,  // DC coupling, high impedance
    DC_50 = 1,  // DC coupling, 50 Ω termination
    AC    = 2,  // AC coupling, high impedance
    AC_50 = 3   // AC coupling, 50 Ω termination
}
