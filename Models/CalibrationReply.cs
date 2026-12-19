namespace ohmscilloscope.Models;

/// <summary>
/// Answer of the device to a calibration read or write: the factor it stores for the channel.
/// Valid only when <see cref="Status"/> is <see cref="ConfigStatus.Ok"/>.
/// </summary>
public readonly record struct CalibrationReply(ConfigStatus Status, float Factor);
