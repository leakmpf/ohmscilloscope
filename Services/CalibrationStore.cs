using System.Text.Json;
using System.Text.Json.Serialization;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>
/// Reads and writes the <see cref="GainCalibration"/> as JSON in the app data directory.
/// The file belongs to the hardware this app runs with, so it is kept on the device and
/// survives app updates.
/// </summary>
public class CalibrationStore
{
    private const string FileName     = "calibration.json";
    private const string TempFileName = "calibration.json.tmp";

    private readonly string _tempFilePath = Path.Combine(FileSystem.AppDataDirectory, TempFileName);
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    // Newest JSON not written yet. Quick taps start several saves; only the newest one counts.
    private string? _pendingJson;

    /// <summary>Full path of the calibration file.</summary>
    public string FilePath { get; } = Path.Combine(FileSystem.AppDataDirectory, FileName);

    /// <summary>
    /// Reads the calibration. Null when there is no file yet or it cannot be read;
    /// a broken file is logged and then ignored.
    /// Synchronous: the file is tiny and read once at startup.
    /// </summary>
    public GainCalibration? Load()
    {
        if (!File.Exists(FilePath))
            return null;

        try
        {
            string json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize(json, CalibrationJsonContext.Default.GainCalibration);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _ = ErrorLogger.LogErrorAsync($"Failed to read the calibration file {FilePath}", exception);
            return null;
        }
    }

    /// <summary>
    /// Writes the calibration. Returns false when it could not be written (logged).
    /// Saves never interleave, and a save that finds a newer one waiting writes that one.
    /// </summary>
    public async Task<bool> SaveAsync(GainCalibration calibration)
    {
        Interlocked.Exchange(
            ref _pendingJson,
            JsonSerializer.Serialize(calibration, CalibrationJsonContext.Default.GainCalibration));

        await _writeLock.WaitAsync();
        try
        {
            string? json = Interlocked.Exchange(ref _pendingJson, null);
            if (json == null)
                return true;   // an earlier save has written this state already

            // Write a temporary file first: a crash while writing must not destroy the last
            // good calibration.
            await File.WriteAllTextAsync(_tempFilePath, json);
            File.Move(_tempFilePath, FilePath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await ErrorLogger.LogErrorAsync($"Failed to write the calibration file {FilePath}", exception);
            return false;
        }
        finally
        {
            _writeLock.Release();
        }
    }
}

/// <summary>
/// Source-generated JSON serialization: needs no reflection, so trimming on Android
/// cannot remove what the serializer needs.
/// </summary>
[JsonSerializable(typeof(GainCalibration))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal partial class CalibrationJsonContext : JsonSerializerContext
{
}
