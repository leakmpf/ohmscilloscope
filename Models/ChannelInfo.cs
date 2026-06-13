using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ohmscilloscope.Helpers;

namespace ohmscilloscope.Models;

public class ChannelInfo : INotifyPropertyChanged
{
    private static readonly ushort[] GainSteps =
        Enumerable.Range(0, 10).Select(i => (ushort)Math.Round(i * 1023.0 / 9)).ToArray();

    // Display-side Volt/Div in V/div (never sent to hardware).
    // The < > buttons jump along this 1-2-5 sequence; slider and typed entry move
    // on the finer 2-significant-digit grid (see QuantizeVoltDiv).
    private static readonly float[] VoltDivButtonSteps = [0.01f, 0.02f, 0.05f, 0.1f, 0.2f, 0.5f, 1.0f, 2.0f];

    public const float MinVoltDiv = 0.01f;
    public const float MaxVoltDiv = 2.0f;

    private bool _isVisible = true;
    private float _positionOffset;
    private int _gainIndex;
    // Default 0.5 V/div: VREF (2.5 V) fills exactly ±5 divisions (full display).
    private float _voltDivVolts = 0.5f;
    private bool _isVoltDivEntryVisible;
    private string _voltDivEntryText = "";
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
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IncreaseVoltDivButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DecreaseVoltDivButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IncreaseVoltDivButtonTextColor)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DecreaseVoltDivButtonTextColor)));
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
    public string GainText  => GainSteps[GainIndex].ToString();

    public Color IncreaseGainButtonBackground => IsVisible && GainIndex < 9 ? DisplayColor : AppRes.Color("OscControlBg");
    public Color DecreaseGainButtonBackground => IsVisible && GainIndex > 0 ? DisplayColor : AppRes.Color("OscControlBg");
    public Color IncreaseGainButtonTextColor  => IsVisible && GainIndex < 9 ? Colors.Black : AppRes.Color("OscControlText");
    public Color DecreaseGainButtonTextColor  => IsVisible && GainIndex > 0 ? Colors.Black : AppRes.Color("OscControlText");

    public float VoltDivVolts
    {
        get => _voltDivVolts;
        set
        {
            float quantized = QuantizeVoltDiv(value, roundUp: false);
            if (MathF.Abs(_voltDivVolts - quantized) < 1e-6f) return;
            _voltDivVolts = quantized;
            var ch = PropertyChanged;
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(VoltDivVolts)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(VoltDivSliderLogValue)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(VoltDivText)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IncreaseVoltDivButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DecreaseVoltDivButtonBackground)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(IncreaseVoltDivButtonTextColor)));
            ch?.Invoke(this, new PropertyChangedEventArgs(nameof(DecreaseVoltDivButtonTextColor)));
        }
    }

    // Log-mapped slider gateway: [-2 .. log10(2)] covers 10 mV/div .. 2 V/div.
    // The VoltDivVolts setter snaps onto the grid and re-raises this property,
    // so the slider thumb settles on the quantized position.
    public float VoltDivSliderLogValue
    {
        get => MathF.Log10(_voltDivVolts);
        set => VoltDivVolts = MathF.Pow(10f, value);
    }

    public string VoltDivText => _voltDivVolts < 1f
        ? $"{(int)MathF.Round(_voltDivVolts * 1000f)}mV/div"
        : MathF.Abs(_voltDivVolts - MathF.Round(_voltDivVolts)) < 0.005f
            ? $"{(int)MathF.Round(_voltDivVolts)}V/div"
            : $"{_voltDivVolts:F1}V/div";

    public bool IsVoltDivEntryVisible
    {
        get => _isVoltDivEntryVisible;
        set
        {
            if (_isVoltDivEntryVisible == value) return;
            _isVoltDivEntryVisible = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVoltDivEntryVisible)));
        }
    }

    public string VoltDivEntryText
    {
        get => _voltDivEntryText;
        set
        {
            if (_voltDivEntryText == value) return;
            _voltDivEntryText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VoltDivEntryText)));
        }
    }

    public Color IncreaseVoltDivButtonBackground => IsVisible && _voltDivVolts < MaxVoltDiv - 1e-5f ? DisplayColor : AppRes.Color("OscControlBg");
    public Color DecreaseVoltDivButtonBackground => IsVisible && _voltDivVolts > MinVoltDiv + 1e-5f ? DisplayColor : AppRes.Color("OscControlBg");
    public Color IncreaseVoltDivButtonTextColor  => IsVisible && _voltDivVolts < MaxVoltDiv - 1e-5f ? Colors.Black : AppRes.Color("OscControlText");
    public Color DecreaseVoltDivButtonTextColor  => IsVisible && _voltDivVolts > MinVoltDiv + 1e-5f ? Colors.Black : AppRes.Color("OscControlText");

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
    public ICommand IncreaseVoltDivCommand { get; }
    public ICommand DecreaseVoltDivCommand { get; }
    public ICommand ShowVoltDivEntryCommand { get; }
    public ICommand CommitVoltDivEntryCommand { get; }

    public ChannelInfo(int index, Color color)
    {
        Index = index;
        DisplayNumber = (index + 1).ToString();
        DisplayColor = color;

        IncreaseGainCommand = new RelayCommand(() => { if (GainIndex < 9) GainIndex++; });
        DecreaseGainCommand = new RelayCommand(() => { if (GainIndex > 0) GainIndex--; });
        IncreaseVoltDivCommand = new RelayCommand(() =>
        {
            IsVoltDivEntryVisible = false;
            // Snap to the next 1-2-5 step above the current value.
            float next = VoltDivButtonSteps.FirstOrDefault(s => s > _voltDivVolts + 1e-5f);
            if (next > 0f) VoltDivVolts = next;
        });
        DecreaseVoltDivCommand = new RelayCommand(() =>
        {
            IsVoltDivEntryVisible = false;
            // Snap to the next 1-2-5 step below the current value.
            float prev = VoltDivButtonSteps.LastOrDefault(s => s < _voltDivVolts - 1e-5f);
            if (prev > 0f) VoltDivVolts = prev;
        });
        ShowVoltDivEntryCommand = new RelayCommand(() =>
        {
            // Seed entry without the "/div" suffix so it's ready to edit.
            VoltDivEntryText = VoltDivText.Replace("/div", "");
            IsVoltDivEntryVisible = true;
        });
        CommitVoltDivEntryCommand = new RelayCommand(() =>
        {
            float? parsed = ParseVoltDivEntry(VoltDivEntryText);
            if (parsed.HasValue)
                VoltDivVolts = QuantizeVoltDiv(parsed.Value, roundUp: true);
            IsVoltDivEntryVisible = false;
        });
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

    /// <summary>
    /// Snaps a volts/div value onto the 2-significant-digit grid: the quantum is 10%
    /// of the current decade (1 mV in [10,100) mV, 10 mV in [0.1,1) V, 0.1 V in [1,2] V).
    /// Typed entry values round up to the next grid value; everything else rounds to nearest.
    /// </summary>
    private static float QuantizeVoltDiv(float volts, bool roundUp)
    {
        volts = Math.Clamp(volts, MinVoltDiv, MaxVoltDiv);
        double decade  = Math.Pow(10, Math.Floor(Math.Log10(volts)));
        double quantum = decade / 10.0;
        double units   = volts / quantum;
        // Epsilon keeps values already on the grid from being bumped up a step.
        double snapped = roundUp ? Math.Ceiling(units - 1e-4) : Math.Round(units);
        return (float)Math.Clamp(snapped * quantum, MinVoltDiv, MaxVoltDiv);
    }

    private static float? ParseVoltDivEntry(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        text = text.Trim().ToLowerInvariant().Replace(" ", "").Replace("/div", "");

        float multiplier = 1f;
        if (text.EndsWith("mv"))
        {
            multiplier = 1e-3f;
            text = text[..^2];
        }
        else if (text.EndsWith("v"))
        {
            text = text[..^1];
        }

        if (!float.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float value))
            return null;

        return value * multiplier; // Range clamping happens in QuantizeVoltDiv.
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
