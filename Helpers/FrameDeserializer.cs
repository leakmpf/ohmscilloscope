using System.Text.Json;
using System.Text.Json.Serialization;

namespace ohmscilloscope.Helpers
{
    /// <summary>
    /// DTO matching the JSON structure received from the oscilloscope.
    /// </summary>
    public class ReceivedFrame
    {
        [JsonPropertyName("Rate")]
        public int Rate { get; set; }

        [JsonPropertyName("Samples")]
        public float[][] Samples { get; set; } = [];

        /// <summary>
        /// Deserializes a <see cref="ReceivedFrame"/> from a JSON string.
        /// </summary>
        public static ReceivedFrame FromJson(string json) =>
            JsonSerializer.Deserialize<ReceivedFrame>(json)
            ?? throw new InvalidOperationException("Failed to deserialize frame JSON.");

        /// <summary>
        /// Saves Frame to a JSON file for debugging purposes. 
        /// </summary>
        public static async Task SaveFrame(string receivedFrame)
        {
            const string fileName = "ReceivedFrame.json";

            // Get app data directory (platform-specific)
            string appDataPath = FileSystem.AppDataDirectory;
            string resultsFolder = Path.Combine(appDataPath, "results");

            // Create results directory if it doesn't exist
            if (!Directory.Exists(resultsFolder))
            {
                Directory.CreateDirectory(resultsFolder);
            }

            // Write to file
            string filePath = Path.Combine(resultsFolder, fileName);
            await File.WriteAllTextAsync(filePath, receivedFrame);
        }
    }
}
