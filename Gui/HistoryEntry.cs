using HanScan.Recognition;

namespace HanScan.Gui
{
    /// <summary>
    /// Una traducción del historial. No guarda la imagen: solo el texto que
    /// se mostró, para que el historial sea liviano.
    /// </summary>
    internal sealed class HistoryEntry
    {
        public HistoryEntry(DateTime timestamp, RecognitionResult result)
        {
            Timestamp = timestamp;
            Korean = result.Korean;
            Romanization = result.Romanization;
            Spanish = result.Spanish;
        }

        public DateTime Timestamp { get; }

        public string Korean { get; }

        public string? Romanization { get; }

        public string? Spanish { get; }
    }
}
