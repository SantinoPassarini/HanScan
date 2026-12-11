namespace HanScan.Translation
{
    /// <summary>
    /// Error del servicio de traducción o de la red. Incluye el código HTTP,
    /// pero nunca datos de autenticación.
    /// </summary>
    internal sealed class TranslationException : Exception
    {
        public TranslationException(string message, int? statusCode = null, Exception? innerException = null)
            : base(message, innerException)
        {
            StatusCode = statusCode;
        }

        public int? StatusCode { get; }
    }
}
