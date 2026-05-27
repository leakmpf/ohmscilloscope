namespace ohmscilloscope.Models;

/// <summary>
/// Settings that are sent to the physical oscilloscope hardware.
/// Changes here affect what the device measures and how it triggers.
/// </summary>
public class DeviceSettings
{
    public int TriggerChannel { get; set; }
    public float TriggerValue { get; set; }
    public CouplingMode Coupling { get; set; } = CouplingMode.DC;
    public TriggerEdgeMode TriggerEdgeMode { get; set; } = TriggerEdgeMode.Rising;
}
