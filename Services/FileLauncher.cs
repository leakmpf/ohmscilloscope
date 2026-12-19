using ohmscilloscope.Helpers;

namespace ohmscilloscope.Services;

/// <summary><see cref="IFileLauncher"/> with the MAUI launcher.</summary>
public class FileLauncher : IFileLauncher
{
    public async Task<bool> OpenPackageFileAsync(string fileName)
    {
        try
        {
            // Package files are not real files on Android (they live inside the APK), and other
            // apps cannot read them: copy into the cache, which the launcher can share. Copy on
            // every call, so a replaced file in a new build is never shadowed by an old copy.
            string path = Path.Combine(FileSystem.CacheDirectory, fileName);
            await using (Stream source = await FileSystem.OpenAppPackageFileAsync(fileName))
            {
                try
                {
                    await using FileStream target = File.Create(path);
                    await source.CopyToAsync(target);
                }
                catch (IOException) when (File.Exists(path))
                {
                    // The player still has the last copy open: it is from this build, reuse it.
                }
            }

            return await Launcher.Default.OpenAsync(new OpenFileRequest { File = new ReadOnlyFile(path) });
        }
        catch (FileNotFoundException)
        {
            // The file is not part of this build: the caller tells the user.
            return false;
        }
        catch (Exception exception)
        {
            await ErrorLogger.LogErrorAsync($"Could not open {fileName}", exception);
            return false;
        }
    }
}
