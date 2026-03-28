using ohmscilloscope.Drawing;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;
using ohmscilloscope.ViewModels;

namespace ohmscilloscope.Views;

/// <summary>
/// Minimal code-behind: wires up the drawable and handles
/// the few interactions that require direct view access.
/// </summary>
public partial class MainPage : ContentPage
{
    private readonly OscilloscopeViewModel _vm;

    public MainPage()
    {
        _vm = new OscilloscopeViewModel();
        BindingContext = _vm;

        InitializeComponent();

        var drawable = new OscilloscopeDrawable(
            _vm.Data, _vm.Device, _vm.Display, _vm.GetChannelColorKeys());

        OscilloscopeDisplay.Drawable = drawable;

        _vm.DisplayInvalidated += () =>
            MainThread.BeginInvokeOnMainThread(() => OscilloscopeDisplay.Invalidate());

        _vm.LoadDemoData();
    }

    private void OnAcClicked(object sender, EventArgs e)
    {
        _vm.Coupling = CouplingMode.AC;
        AcBtn.BackgroundColor = AppRes.Color("Accent");
        DcBtn.BackgroundColor = AppRes.Color("OscControlBg");
    }

    private void OnDcClicked(object sender, EventArgs e)
    {
        _vm.Coupling = CouplingMode.DC;
        DcBtn.BackgroundColor = AppRes.Color("Accent");
        AcBtn.BackgroundColor = AppRes.Color("OscControlBg");
    }

    private void OnChannelToggled(object sender, TappedEventArgs e)
    {
        if (sender is not Border border || border.BindingContext is not ChannelInfo ch)
            return;

        _vm.ToggleChannel(ch);

        var label = (Label)border.Content;
        if (ch.IsVisible)
        {
            border.BackgroundColor = ch.DisplayColor;
            border.Stroke = ch.DisplayColor;
            label.TextColor = Colors.Black;
        }
        else
        {
            border.BackgroundColor = Colors.Transparent;
            border.Stroke = ch.DisplayColor.WithAlpha(0.4f);
            label.TextColor = ch.DisplayColor;
        }
    }

    private void OnLoadDemoClicked(object sender, EventArgs e)
    {
        _vm.LoadDemoData();
    }
}
