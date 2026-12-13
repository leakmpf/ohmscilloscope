namespace ohmscilloscope.Helpers;

/// <summary>
/// Logs errors to a text file in the app data directory.
/// </summary>
public static class ErrorLogger
{
    private static readonly string LogFilePath;

    static ErrorLogger()
    {
        string appDataPath    = FileSystem.AppDataDirectory;
        string resultsFolder  = Path.Combine(appDataPath, "results");

        // CreateDirectory is idempotent — no need for an Exists guard.
        Directory.CreateDirectory(resultsFolder);

        LogFilePath = Path.Combine(resultsFolder, "errors.log");
    }

    /// <summary>
    /// Logs an error message with a UTC timestamp to the error log file.
    /// </summary>
    public static async Task LogErrorAsync(string message, Exception? exception = null)
    {
        try
        {
            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fffZ");
            string logEntry  = $"[{timestamp}] {message}";

            if (exception != null)
                logEntry += $"\n  Exception: {exception.Message}\n  StackTrace: {exception.StackTrace}\n";

            await File.AppendAllTextAsync(LogFilePath, logEntry + "\n");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ErrorLogger] Failed to write log entry: {ex.Message}");
        }
    }
}
