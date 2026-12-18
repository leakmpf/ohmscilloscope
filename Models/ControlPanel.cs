namespace ohmscilloscope.Models;

/// <summary>
/// The menu shown in the control panel below the acquisition buttons. Only one at a time:
/// the soft keys under the display open Connection, Calibration, Ask AI, Math, Measure or Cursor,
/// pressing the key again returns to Main.
/// </summary>
public enum ControlPanel
{
    /// <summary>Display mode, time base, trigger and channels.</summary>
    Main,

    /// <summary>Automatic measurements of one channel.</summary>
    Measure,

    /// <summary>Two time cursors and two voltage cursors.</summary>
    Cursor,

    /// <summary>A trace computed from two channels: A + B, A − B or A × B.</summary>
    Math,

    /// <summary>Correction factor per channel, to match the display to a known signal.</summary>
    Calibration,

    /// <summary>Chat with the scope assistant.</summary>
    AskAi,

    /// <summary>Receive counters of the UDP stream, to check the WiFi connection.</summary>
    Connection
}
