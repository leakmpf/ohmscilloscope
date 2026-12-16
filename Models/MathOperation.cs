namespace ohmscilloscope.Models;

/// <summary>How the math trace combines its two sources A and B.</summary>
public enum MathOperation
{
    /// <summary>A + B, in volts.</summary>
    Add,

    /// <summary>A − B, in volts. Shows the difference of two probes, e.g. across a component.</summary>
    Subtract,

    /// <summary>A × B, in square volts. With a current shunt on B it is proportional to the power.</summary>
    Multiply
}
