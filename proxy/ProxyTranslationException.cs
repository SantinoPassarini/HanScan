namespace HanScan.Proxy
{
    /// <summary>
    /// Error del proxy o del servicio de traducción. Incluye el estado HTTP que
    /// se devuelve al cliente, pero nunca la key ni las cabeceras de autenticación.
    /// </summary>
    internal sealed class ProxyTranslationException : Exception
    {
        public ProxyTranslationException(string message, int statusCode, Exception? innerException = null)
            : base(message, innerException)
        {
            StatusCode = statusCode;
        }

        public int StatusCode { get; }
    }
}
