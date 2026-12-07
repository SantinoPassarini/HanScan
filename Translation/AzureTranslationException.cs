namespace HanScan.Translation
{
    /// <summary>
    /// Error devuelto por Azure o por la red. Incluye el código HTTP, pero
    /// nunca la key ni las cabeceras de autenticación.
    /// </summary>
    internal sealed class AzureTranslationException : Exception
    {
        public AzureTranslationException(string message, int? statusCode = null, Exception? innerException = null)
            : base(message, innerException)
        {
            StatusCode = statusCode;
        }

        public int? StatusCode { get; }
    }
}
