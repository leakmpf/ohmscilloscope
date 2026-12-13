namespace ohmscilloscope.Models;

/// <summary>
/// Result of a RECONFIG. Values 0..5 are the status byte of the ESP's ACK
/// (cfg_status_t in ohmszi_config_types.h); values from 100 on are frontend-side results.
/// </summary>
public enum ConfigStatus : byte
{
    Ok             = 0,
    Invalid        = 1,     // the ESP rejected a field (e.g. unknown coupling bits)
    Busy           = 2,     // the ESP's ADC task did not reach its checkpoint in time
    PotiFailed     = 3,     // poti write/readback failed
    MuxFailed      = 4,     // coupling switch GPIO failed
    NoHardware     = 5,     // potis/mux were not initialised at boot
    NoAck          = 100,   // no answer within the timeout
    SendFailed     = 101,   // could not send the packet
    AlreadyRunning = 102,   // a RECONFIG is already in progress
}
