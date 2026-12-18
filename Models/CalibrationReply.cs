namespace ohmscilloscope.Models;

/// <summary>
/// Answer of the ESP to a calibration read or write: the input range in volts and the factor
/// the ESP stores for it. Valid only when <see cref="Status"/> is <see cref="ConfigStatus.Ok"/>.
/// </summary>
public readonly record struct CalibrationReply(ConfigStatus Status, ushort RangeVolts, float Factor);
