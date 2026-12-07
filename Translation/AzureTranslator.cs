using System.Collections.Concurrent;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HanScan.Translation
{
    /// <summary>
    /// Traductor de Azure (Translator v3). De coreano a español.
    /// Es deliberadamente una clase concreta: por ahora hay un solo proveedor.
    /// </summary>
    internal sealed class AzureTranslator : IDisposable
    {
        private const string ApiVersion = "3.0";
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

        private readonly TranslationSettings _settings;
        private readonly HttpClient _http = new() { Timeout = RequestTimeout };
        private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.Ordinal);

        public AzureTranslator(TranslationSettings settings)
        {
            _settings = settings;
        }

        /// <summary>
        /// Traduce un texto. Lanza <see cref="AzureTranslationException"/> si Azure
        /// responde con error o si la respuesta no tiene el formato esperado.
        /// </summary>
        public async Task<string> TranslateAsync(
            string text,
            string from = "ko",
            string to = "es",
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new ArgumentException("No hay texto para traducir.", nameof(text));

            // Si la misma captura se repite, no se gasta cuota ni se espera de nuevo.
            var cacheKey = $"{from}|{to}|{text}";
            if (_cache.TryGetValue(cacheKey, out var cached))
                return cached;

            var uri = $"{_settings.Endpoint}/translate?api-version={ApiVersion}&from={from}&to={to}";

            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            request.Headers.Add("Ocp-Apim-Subscription-Key", _settings.Key);
            if (!string.IsNullOrEmpty(_settings.Region))
                request.Headers.Add("Ocp-Apim-Subscription-Region", _settings.Region);

            var payload = JsonSerializer.Serialize(new[] { new { Text = text } });
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            string body;
            int statusCode;
            string? reasonPhrase;

            try
            {
                using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                statusCode = (int)response.StatusCode;
                reasonPhrase = response.ReasonPhrase;
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AzureTranslationException(
                    $"Azure no respondió en {RequestTimeout.TotalSeconds:0} segundos.",
                    innerException: ex);
            }
            catch (HttpRequestException ex)
            {
                throw new AzureTranslationException(
                    $"No se pudo conectar con Azure: {ex.Message}",
                    innerException: ex);
            }

            if (statusCode is < 200 or > 299)
            {
                throw new AzureTranslationException(
                    $"Azure respondió {statusCode} {reasonPhrase}. {DescribeError(body)}",
                    statusCode);
            }

            var translated = ParseTranslation(body);
            _cache[cacheKey] = translated;
            return translated;
        }

        private static string ParseTranslation(string body)
        {
            TranslationItem[]? items;
            try
            {
                items = JsonSerializer.Deserialize<TranslationItem[]>(body);
            }
            catch (JsonException ex)
            {
                throw new AzureTranslationException(
                    $"La respuesta de Azure no es JSON válido: {ex.Message}",
                    innerException: ex);
            }

            var translated = items?.FirstOrDefault()?.Translations?.FirstOrDefault()?.Text;
            if (string.IsNullOrWhiteSpace(translated))
            {
                throw new AzureTranslationException(
                    "Azure respondió sin texto traducido. Revisá el idioma de origen (ko) y el de destino (es).");
            }

            return translated;
        }

        /// <summary>
        /// Extrae el código y el mensaje del cuerpo de error de Azure.
        /// No incluye datos de autenticación.
        /// </summary>
        private static string DescribeError(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return "Sin detalle.";

            try
            {
                using var document = JsonDocument.Parse(body);
                if (document.RootElement.TryGetProperty("error", out var error))
                {
                    var code = error.TryGetProperty("code", out var codeElement)
                        ? codeElement.ToString()
                        : "?";
                    var message = error.TryGetProperty("message", out var messageElement)
                        ? messageElement.GetString()
                        : null;

                    return string.IsNullOrWhiteSpace(message)
                        ? $"Código {code}."
                        : $"Código {code}: {message}";
                }
            }
            catch (JsonException)
            {
                // El cuerpo no era JSON; se muestra recortado más abajo.
            }

            return body.Length <= 300 ? body : body[..300] + "…";
        }

        public void Dispose()
        {
            _http.Dispose();
        }

        private sealed class TranslationItem
        {
            [JsonPropertyName("translations")]
            public TranslationText[]? Translations { get; set; }
        }

        private sealed class TranslationText
        {
            [JsonPropertyName("text")]
            public string? Text { get; set; }
        }
    }
}
