namespace ohmscilloscope.Models;

public class AcquisitionResult
{
    public AcquisitionDisplayState State { get; init; }

    // Full buffer: ~200 divs for no-trigger; ~200 divs for triggered (full pre + full post)
    public float[][] DisplaySamples { get; init; } = [];

    // true  → show from end (no-trigger: most recent data on right)
    // false → position-based window around TriggerPointIndex (triggered)
    public bool DisplayFromEnd { get; init; }

    // Index within DisplaySamples where the trigger event occurs.
    // -1 for no-trigger results.
    public int TriggerPointIndex { get; init; } = -1;
}
