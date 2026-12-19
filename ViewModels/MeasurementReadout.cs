using CommunityToolkit.Mvvm.ComponentModel;
using ohmscilloscope.Helpers;

namespace ohmscilloscope.ViewModels;

/// <summary>One line of a readout menu (measure, connection): a fixed name and the current value.</summary>
public partial class MeasurementReadout : ObservableObject
{
    [ObservableProperty]
    private string valueText = UnitFormat.NoValue;

    public MeasurementReadout(string name)
    {
        Name = name;
    }

    public string Name { get; }
}
