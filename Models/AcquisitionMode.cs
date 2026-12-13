namespace ohmscilloscope.Models;

/// <summary>
/// The RUN / SINGLE / STOP button: whether received samples are captured.
/// SINGLE switches back to Stop after the first triggered capture.
/// </summary>
public enum AcquisitionMode { Stop, Run, Single }
