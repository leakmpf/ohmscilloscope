using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;

namespace ohmscilloscope.Models;

public class ChannelInfo : INotifyPropertyChanged
{
    private static readonly ushort[] GainSteps =
        Enumerable.Range(0, 10).Select(i => (ushort)Math.Round(i * 1023.0 / 9)).ToArray();

    private bool _isVisible = true;
    private float _positionOffset;
    private int _gainIndex;
    private CouplingMode _coupling = CouplingMode.DC;

    public int Index { get; }
    public string DisplayNumber { get; }
    public Color DisplayColor { get; }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value) return;
            _isVisible = value;
            var ch = PropertyChanged;
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IncreaseGainButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DecreaseGainButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IncreaseGainButtonTextColor)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DecreaseGainButtonTextColor)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(AcButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DcButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(AcButtonTextColor)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DcButtonTextColor)));
        }
    }

    public float PositionOffset
    {
        get => _positionOffset;
        set
        {
            if (Math.Abs(_positionOffset - value) < 0.01f) return;
            _positionOffset = value;
            var ch = PropertyChanged;
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(PositionOffset)));
        }
    }

    public int GainIndex
    {
        get => _gainIndex;
        set
        {
            if (_gainIndex == value) return;
            _gainIndex = value;
            var ch = PropertyChanged;
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(GainIndex)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(GainValue)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(GainText)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IncreaseGainButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DecreaseGainButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IncreaseGainButtonTextColor)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DecreaseGainButtonTextColor)));
        }
    }

    public ushort GainValue => GainSteps[GainIndex];
    public string GainText => GainSteps[GainIndex].ToString();

    public Color IncreaseGainButtonBackground => IsVisible && GainIndex < 9 ? DisplayColor : AppRes.Color("OscControlBg");
    public Color DecreaseGainButtonBackground => IsVisible && GainIndex > 0 ? DisplayColor : AppRes.Color("OscControlBg");
    public Color IncreaseGainButtonTextColor  => IsVisible && GainIndex < 9 ? Colors.Black : AppRes.Color("OscControlText");
    public Color DecreaseGainButtonTextColor  => IsVisible && GainIndex > 0 ? Colors.Black : AppRes.Color("OscControlText");

    public CouplingMode Coupling
    {
        get => _coupling;
        set
        {
            if (_coupling == value) return;
            _coupling = value;
            var ch = PropertyChanged;
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(Coupling)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(AcButtonText)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DcButtonText)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(AcButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DcButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(AcButtonTextColor)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DcButtonTextColor)));
        }
    }

    public string AcButtonText => Coupling == CouplingMode.AC_50 ? "AC 50Ω" : "AC";
    public string DcButtonText => Coupling == CouplingMode.DC_50 ? "DC 50Ω" : "DC";

    public Color AcButtonBackground => IsVisible && (Coupling is CouplingMode.AC or CouplingMode.AC_50)
        ? DisplayColor : AppRes.Color("OscControlBg");
    public Color DcButtonBackground => IsVisible && (Coupling is CouplingMode.DC or CouplingMode.DC_50)
        ? DisplayColor : AppRes.Color("OscControlBg");
    public Color AcButtonTextColor  => IsVisible && (Coupling is CouplingMode.AC or CouplingMode.AC_50)
        ? Colors.Black : AppRes.Color("OscControlText");
    public Color DcButtonTextColor  => IsVisible && (Coupling is CouplingMode.DC or CouplingMode.DC_50)
        ? Colors.Black : AppRes.Color("OscControlText");

    public ICommand IncreaseGainCommand { get; }
    public ICommand DecreaseGainCommand { get; }
    public ICommand SetCouplingCommand { get; }

    public ChannelInfo(int index, Color color)
    {
        Index = index;
        DisplayNumber = (index + 1).ToString();
        DisplayColor = color;

        IncreaseGainCommand = new RelayCommand(() => { if (GainIndex < 9) GainIndex++; });
        DecreaseGainCommand = new RelayCommand(() => { if (GainIndex > 0) GainIndex--; });
        SetCouplingCommand = new RelayCommand<string>(group =>
        {
            Coupling = group switch
            {
                "DC" => Coupling == CouplingMode.DC ? CouplingMode.DC_50 : CouplingMode.DC,
                "AC" => Coupling == CouplingMode.AC ? CouplingMode.AC_50 : CouplingMode.AC,
                _    => Coupling
            };
        });
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
