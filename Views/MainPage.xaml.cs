using ohmscilloscope.Drawing;
using ohmscilloscope.ViewModels;

namespace ohmscilloscope.Views;

/// <summary>
/// Minimal code-behind: wires up the drawable, which reads the ViewModel's display
/// models, and redraws it when the ViewModel asks for it.
/// </summary>
public partial class MainPage : ContentPage
{
    private readonly OscilloscopeViewModel _viewModel;

    public MainPage(OscilloscopeViewModel viewModel)
    {
        _viewModel = viewModel;
        BindingContext = _viewModel;

        InitializeComponent();

        OscilloscopeDisplay.Drawable = new OscilloscopeDrawable(_viewModel.Data, _viewModel.Display);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.DisplayInvalidated += OnDisplayInvalidated;
        OscilloscopeDisplay.Invalidate();   // catch up on changes made while the page was hidden
    }

    protected override void OnDisappearing()
    {
        _viewModel.DisplayInvalidated -= OnDisplayInvalidated;
        base.OnDisappearing();
    }

    // DisplayInvalidated is raised on the main thread.
    private void OnDisplayInvalidated() => OscilloscopeDisplay.Invalidate();
}
