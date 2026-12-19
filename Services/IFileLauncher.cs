namespace ohmscilloscope.Services;

/// <summary>
/// Opens a file that ships with the app in the system's default app, so ViewModels need no
/// platform API.
/// </summary>
public interface IFileLauncher
{
    /// <summary>Opens the app package file <paramref name="fileName"/>; false if it is missing or no app could open it.</summary>
    Task<bool> OpenPackageFileAsync(string fileName);
}
