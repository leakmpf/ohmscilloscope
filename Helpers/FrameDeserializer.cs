using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.IO;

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
        /// Loads the embedded dummy data from the assembly resources.
        /// </summary>
        public static ReceivedFrame LoadEmbeddedDummy()
        {
            var assembly = typeof(ReceivedFrame).Assembly;
            const string resourceName = "ohmscilloscope.DummyData.ReceivedFrame.json";

            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException($"Embedded resource '{resourceName}' not found.");
            using var reader = new StreamReader(stream);

            return FromJson(reader.ReadToEnd());
        }
    }
}
