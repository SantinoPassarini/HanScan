namespace HanScan.Recognition
{
    /// <summary>
    /// Resultado de procesar una imagen: lo que leyó el OCR, la romanización
    /// local y la traducción. Los errores no lanzan excepción para que la
    /// interfaz pueda mostrar lo que sí se pudo calcular.
    /// </summary>
    internal sealed class RecognitionResult
    {
        public string Korean { get; init; } = string.Empty;

        public string? Romanization { get; init; }

        public string? Spanish { get; init; }

        /// <summary>Error que impide mostrar texto (por ejemplo, OCR vacío).</summary>
        public string? Error { get; init; }

        /// <summary>Error de traducción; el coreano y la romanización se conservan.</summary>
        public string? TranslationError { get; init; }

        public bool HasText => !string.IsNullOrWhiteSpace(Korean);

        public static RecognitionResult Failure(string message) => new() { Error = message };
    }
}
