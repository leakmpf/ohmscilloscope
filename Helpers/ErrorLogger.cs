using System;
using System.IO;
using System.Threading.Tasks;

namespace ohmscilloscope.Helpers
{
    /// <summary>
    /// Logs errors to a text file in the app data directory.
    /// </summary>
    public static class ErrorLogger
    {
        private static readonly string _logFilePath;

        static ErrorLogger()
        {
            string appDataPath = FileSystem.AppDataDirectory;
            string resultsFolder = Path.Combine(appDataPath, "results");

            if (!Directory.Exists(resultsFolder))
                Directory.CreateDirectory(resultsFolder);

            _logFilePath = Path.Combine(resultsFolder, "errors.log");
        }

        /// <summary>
        /// Logs an error message with timestamp to the error log file.
        /// </summary>
        public static async Task LogErrorAsync(string message, Exception? exception = null)
        {
            try
            {
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                string logEntry = $"[{timestamp}] {message}";

                if (exception != null)
                    logEntry += $"\n  Exception: {exception.Message}\n  StackTrace: {exception.StackTrace}\n";

                await File.AppendAllTextAsync(_logFilePath, logEntry + "\n");
            }
            catch
            {
                // Ignore logging errors
            }
        }
    }
}
