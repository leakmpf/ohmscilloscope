namespace ohmscilloscope.Models;

/// <summary>
/// Result of a configuration or calibration request. Values 0..6 are the status byte of the
/// device's reply; values from 100 on are frontend-side results.
/// </summary>
public enum ConfigStatus : byte
{
    Ok             = 0,
    Invalid        = 1,     // the device rejected a field (e.g. unknown coupling bits)
    Busy           = 2,     // the device was busy and changed nothing
    ApplyFailed    = 3,     // the device could not apply the settings
    CouplingFailed = 4,     // the device could not switch the coupling
    NotReady       = 5,     // the device did not start up correctly
    StorageFailed  = 6,     // the device could not read or store the calibration
    NoAck          = 100,   // no answer within the timeout
    SendFailed     = 101,   // could not send the packet
    AlreadyRunning = 102,   // an earlier request took too long, so this one was not sent
}
