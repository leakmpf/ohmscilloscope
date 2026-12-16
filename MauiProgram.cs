using Microsoft.Extensions.Logging;
using ohmscilloscope.Services;
using ohmscilloscope.ViewModels;
using ohmscilloscope.Views;

namespace ohmscilloscope;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        OutlinedSlider.RegisterOutline();

        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<CalibrationStore>();
        builder.Services.AddSingleton<IFileLauncher, FileLauncher>();
        builder.Services.AddSingleton<OscilloscopeViewModel>();
        builder.Services.AddTransient<MainPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
