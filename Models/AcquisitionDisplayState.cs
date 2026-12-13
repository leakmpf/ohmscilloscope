namespace ohmscilloscope.Models;

/// <summary>
/// What the display currently shows; drives the color of the display border.
/// </summary>
public enum AcquisitionDisplayState
{
    /// <summary>No data is arriving from the device (no connection to the ESP).</summary>
    NoData,

    /// <summary>Data is arriving, acquisition is stopped.</summary>
    Stopped,

    /// <summary>RUN or SINGLE, waiting for the first capture.</summary>
    Searching,

    /// <summary>The last capture found no trigger edge (untriggered picture).</summary>
    NoTriggerFound,

    /// <summary>The last capture is aligned on a trigger edge.</summary>
    TriggerFound
}
