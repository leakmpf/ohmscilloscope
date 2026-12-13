namespace ohmscilloscope.Services;

/// <summary>
/// Shows messages to the user, so ViewModels never reach into a Page.
/// </summary>
public interface IDialogService
{
    /// <summary>Shows a modal alert and completes when the user closes it.</summary>
    Task ShowAlertAsync(string title, string message, string cancel = "OK");
}
