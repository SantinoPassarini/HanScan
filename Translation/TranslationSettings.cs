using System.Text.Json;

namespace HanScan.Translation
{
    /// <summary>
    /// Configuración del traductor de Azure.
    /// Prioridad: variables de entorno, después %APPDATA%\HanScan\settings.json.
    /// </summary>
    internal sealed class TranslationSettings
    {
        public const string DefaultEndpoint = "https://api.cognitive.microsofttranslator.com";

        private TranslationSettings(string key, string region, string endpoint)
        {
            Key = key;
            Region = region;
            Endpoint = endpoint;
        }

        /// <summary>Clave del recurso de Azure. Nunca se muestra en pantalla.</summary>
        public string Key { get; }

        /// <summary>Región del recurso, por ejemplo "brazilsouth". Puede quedar vacía.</summary>
        public string Region { get; }

        public string Endpoint { get; }

        /// <summary>
        /// Ruta del archivo de configuración. Vive fuera del repositorio para que
        /// la key no termine nunca en git.
        /// </summary>
        public static string SettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "HanScan",
            "settings.json");

        /// <summary>
        /// Carga la configuración. Devuelve null y un mensaje listo para mostrar
        /// si falta la key o si el archivo está mal formado.
        /// </summary>
        public static TranslationSettings? TryLoad(out string? error)
        {
            error = null;

            string? key = null;
            string? region = null;
            string? endpoint = null;

            if (File.Exists(SettingsPath))
            {
                try
                {
                    using var document = JsonDocument.Parse(
                        File.ReadAllText(SettingsPath),
                        new JsonDocumentOptions
                        {
                            AllowTrailingCommas = true,
                            CommentHandling = JsonCommentHandling.Skip,
                        });
                    if (document.RootElement.TryGetProperty("azure", out var azure))
                    {
                        key = ReadString(azure, "key");
                        region = ReadString(azure, "region");
                        endpoint = ReadString(azure, "endpoint");
                    }
                }
                catch (JsonException ex)
                {
                    error = $"El archivo {SettingsPath} no es un JSON válido: {ex.Message}";
                    return null;
                }
                catch (IOException ex)
                {
                    error = $"No se pudo leer {SettingsPath}: {ex.Message}";
                    return null;
                }
            }

            // Las variables de entorno pisan al archivo, campo por campo.
            key = Environment.GetEnvironmentVariable("HANSCAN_AZURE_KEY") ?? key;
            region = Environment.GetEnvironmentVariable("HANSCAN_AZURE_REGION") ?? region;
            endpoint = Environment.GetEnvironmentVariable("HANSCAN_AZURE_ENDPOINT") ?? endpoint;

            if (string.IsNullOrWhiteSpace(key))
            {
                error =
                    $"No se encontró la key de Azure. Agregá azure.key en {SettingsPath} " +
                    "o definí la variable de entorno HANSCAN_AZURE_KEY.";
                return null;
            }

            var resolvedEndpoint = string.IsNullOrWhiteSpace(endpoint)
                ? DefaultEndpoint
                : endpoint.Trim().TrimEnd('/');

            if (!Uri.TryCreate(resolvedEndpoint, UriKind.Absolute, out var parsed) ||
                (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp))
            {
                error = $"El endpoint de Azure no es una URL válida: {resolvedEndpoint}";
                return null;
            }

            return new TranslationSettings(
                key.Trim(),
                region?.Trim() ?? string.Empty,
                resolvedEndpoint);
        }

        private static string? ReadString(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.String
                ? property.GetString()
                : null;
    }
}
