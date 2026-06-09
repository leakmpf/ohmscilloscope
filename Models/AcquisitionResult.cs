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

    // Sub-sample offset [0, 1) for the trigger crossing.
    // Linear interpolation between the sample before and the trigger sample:
    //   0 → crossing is exactly at TriggerPointIndex (no shift needed)
    //   0.9 → crossing is 0.9 samples before TriggerPointIndex
    // Applied in the renderer to align the waveform so the exact crossing
    // lands on the H-Pos line rather than the first sample above the threshold.
    public float TriggerSubSampleOffset { get; init; }
}
