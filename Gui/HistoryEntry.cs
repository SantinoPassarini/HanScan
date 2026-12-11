using HanScan.Recognition;

namespace HanScan.Gui
{
    /// <summary>
    /// Una traducción del historial. Guarda los textos y una miniatura JPEG
    /// opcional para poder restaurar la captura sin conservar los temporales.
    /// </summary>
    internal sealed class HistoryEntry
    {
        public HistoryEntry(
            DateTime timestamp,
            RecognitionResult result,
            byte[]? thumbnailJpeg = null)
        {
            Timestamp = timestamp;
            Korean = result.Korean;
            Romanization = result.Romanization;
            Spanish = result.Spanish;
            ThumbnailJpeg = thumbnailJpeg;
        }

        public DateTime Timestamp { get; }

        public string Korean { get; }

        public string? Romanization { get; }

        public string? Spanish { get; }

        /// <summary>Miniatura de la captura, ya codificada, o null si no se pudo.</summary>
        public byte[]? ThumbnailJpeg { get; }
    }
}
