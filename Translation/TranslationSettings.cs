namespace HanScan.Translation
{
    /// <summary>
    /// Configuración del servicio de traducción que usa HanScan.
    /// La URL viene fija de fábrica; la variable de entorno HANSCAN_PROXY_URL
    /// permite apuntar a un proxy local durante el desarrollo.
    /// </summary>
    internal sealed class TranslationSettings
    {
        public const string DefaultEndpoint =
            "https://hanscan-translator-proxy-fkcrfghygse4c5d7.brazilsouth-01.azurewebsites.net";

        public const string EndpointEnvironmentVariable = "HANSCAN_PROXY_URL";

        private TranslationSettings(string endpoint)
        {
            Endpoint = endpoint;
        }

        /// <summary>URL base del proxy, sin barra final.</summary>
        public string Endpoint { get; }

        /// <summary>
        /// Resuelve el endpoint del proxy. Devuelve null y un mensaje listo para
        /// mostrar si la variable de entorno no es una URL válida.
        /// </summary>
        public static TranslationSettings? TryLoad(out string? error)
        {
            error = null;

            var configured = Environment.GetEnvironmentVariable(EndpointEnvironmentVariable);
            var resolved = string.IsNullOrWhiteSpace(configured)
                ? DefaultEndpoint
                : configured.Trim().TrimEnd('/');

            if (!Uri.TryCreate(resolved, UriKind.Absolute, out var parsed) ||
                (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp))
            {
                error = $"La URL del servicio de traducción no es válida: {resolved}";
                return null;
            }

            return new TranslationSettings(resolved);
        }
    }
}
