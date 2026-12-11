using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HanScan.Translation
{
    /// <summary>
    /// Cliente del proxy de traducción de HanScan. El proxy guarda la key de
    /// Azure Translator, así que el cliente nunca ve credenciales.
    /// </summary>
    internal sealed class ProxyTranslator : IDisposable
    {
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

        private readonly TranslationSettings _settings;
        private readonly HttpClient _http = new() { Timeout = RequestTimeout };
        private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.Ordinal);

        public ProxyTranslator(TranslationSettings settings)
        {
            _settings = settings;
        }

        /// <summary>
        /// Traduce un texto. Lanza <see cref="TranslationException"/> si el
        /// servicio responde con error o si la respuesta no tiene el formato
        /// esperado.
        /// </summary>
        public async Task<string> TranslateAsync(
            string text,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new ArgumentException("No hay texto para traducir.", nameof(text));

            // Si la misma captura se repite, no se gasta cuota ni se espera de nuevo.
            if (_cache.TryGetValue(text, out var cached))
                return cached;

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_settings.Endpoint}/api/translate");

            var payload = JsonSerializer.Serialize(new TranslateRequest { Text = text });
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            var (statusCode, body) = await SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (statusCode == (int)HttpStatusCode.TooManyRequests)
            {
                throw new TranslationException(
                    "El servicio de traducción está recibiendo demasiadas solicitudes. " +
                    "Esperá un minuto y volvé a intentar.",
                    statusCode);
            }

            if (statusCode is < 200 or > 299)
            {
                throw new TranslationException(
                    $"El servicio de traducción respondió {statusCode}. {DescribeError(body)}",
                    statusCode);
            }

            var translated = ParseTranslation(body);
            _cache[text] = translated;
            return translated;
        }

        /// <summary>
        /// Consulta /api/health. Devuelve true si el servicio está listo para
        /// traducir; lanza <see cref="TranslationException"/> si no responde.
        /// </summary>
        public async Task<bool> CheckAsync(CancellationToken cancellationToken = default)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{_settings.Endpoint}/api/health");

            var (statusCode, body) = await SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (statusCode is < 200 or > 299)
            {
                // 503 con {"status":"degraded"} = el proxy vive pero no tiene key.
                throw new TranslationException(
                    $"El servicio de traducción respondió {statusCode}. {DescribeError(body)}",
                    statusCode);
            }

            try
            {
                using var document = JsonDocument.Parse(body);
                return document.RootElement.TryGetProperty("configured", out var configured) &&
                       configured.ValueKind == JsonValueKind.True;
            }
            catch (JsonException)
            {
                return true; // Responde bien; el detalle no es crítico.
            }
        }

        private async Task<(int StatusCode, string Body)> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            try
            {
                using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return ((int)response.StatusCode, body);
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TranslationException(
                    $"El servicio de traducción no respondió en {RequestTimeout.TotalSeconds:0} segundos.",
                    innerException: ex);
            }
            catch (HttpRequestException ex)
            {
                throw new TranslationException(
                    $"No se pudo conectar con el servicio de traducción: {ex.Message}",
                    innerException: ex);
            }
        }

        private static string ParseTranslation(string body)
        {
            TranslateResponse? response;
            try
            {
                response = JsonSerializer.Deserialize<TranslateResponse>(body);
            }
            catch (JsonException ex)
            {
                throw new TranslationException(
                    $"La respuesta del servicio de traducción no es JSON válido: {ex.Message}",
                    innerException: ex);
            }

            if (string.IsNullOrWhiteSpace(response?.Translation))
            {
                throw new TranslationException(
                    "El servicio de traducción respondió sin texto traducido.");
            }

            return response.Translation;
        }

        /// <summary>
        /// Extrae el mensaje del cuerpo de error del proxy. No incluye datos
        /// de autenticación.
        /// </summary>
        private static string DescribeError(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return "Sin detalle.";

            try
            {
                using var document = JsonDocument.Parse(body);
                if (document.RootElement.TryGetProperty("error", out var error) &&
                    error.ValueKind == JsonValueKind.String)
                {
                    var message = error.GetString();
                    if (!string.IsNullOrWhiteSpace(message))
                        return message;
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

        private sealed class TranslateRequest
        {
            [JsonPropertyName("text")]
            public string Text { get; set; } = string.Empty;
        }

        private sealed class TranslateResponse
        {
            [JsonPropertyName("translation")]
            public string? Translation { get; set; }
        }
    }
}
