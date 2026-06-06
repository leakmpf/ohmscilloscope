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

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OscilloscopeViewModel.IsTimeDivEntryVisible)
                && _vm.IsTimeDivEntryVisible)
                MainThread.BeginInvokeOnMainThread(() => TimeDivEntry.Focus());
        };
    }

    // Interaction logic moved to the ViewModel (commands & bindable properties).
}
