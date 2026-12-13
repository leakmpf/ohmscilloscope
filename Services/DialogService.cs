namespace ohmscilloscope.Services;

/// <summary>
/// <see cref="IDialogService"/> on the page of the app's first window.
/// </summary>
public class DialogService : IDialogService
{
    public Task ShowAlertAsync(string title, string message, string cancel = "OK")
    {
        Page? page = Application.Current?.Windows.FirstOrDefault()?.Page;
        return page?.DisplayAlertAsync(title, message, cancel) ?? Task.CompletedTask;
    }
}
