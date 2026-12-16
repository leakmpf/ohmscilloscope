namespace ohmscilloscope.Models;

/// <summary>
/// The menu shown in the control panel below the acquisition buttons. Only one at a time:
/// the soft keys under the display open Measure, Cursor, Calibration or Connection, pressing the key again
/// returns to Main.
/// </summary>
public enum ControlPanel
{
    /// <summary>Display mode, time base, trigger and channels.</summary>
    Main,

    /// <summary>Automatic measurements of one channel.</summary>
    Measure,

    /// <summary>Two time cursors and two voltage cursors.</summary>
    Cursor,

    /// <summary>Hardware-specific gain correction factor per channel.</summary>
    Calibration,

    /// <summary>Receive counters of the UDP stream, to check the WiFi connection.</summary>
    Connection
}
