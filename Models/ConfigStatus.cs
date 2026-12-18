namespace ohmscilloscope.Models;

/// <summary>
/// Result of a RECONFIG or calibration request. Values 0..6 are the status byte of the ESP's
/// reply (cfg_status_t in ohmszi_config_types.h); values from 100 on are frontend-side results.
/// </summary>
public enum ConfigStatus : byte
{
    Ok             = 0,
    Invalid        = 1,     // the ESP rejected a field (e.g. unknown coupling bits)
    Busy           = 2,     // the ESP's ADC task did not reach its checkpoint in time
    PotiFailed     = 3,     // poti write/readback failed
    MuxFailed      = 4,     // coupling switch GPIO failed
    NoHardware     = 5,     // potis/mux were not initialised at boot
    StorageFailed  = 6,     // the calibration could not be read from or written to the ESP's NVS
    NoAck          = 100,   // no answer within the timeout
    SendFailed     = 101,   // could not send the packet
    AlreadyRunning = 102,   // a RECONFIG is already in progress, or the device stayed busy
}
