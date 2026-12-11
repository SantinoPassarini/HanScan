using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace HanScan.Proxy
{
    /// <summary>
    /// Cliente de Azure Translator (v3). Solo coreano a español: el proxy no
    /// acepta otros idiomas para acotar el uso y el costo.
    /// </summary>
    public sealed class TranslatorClient : IDisposable
    {
        private const string ApiVersion = "3.0";
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

        private readonly ProxyOptions _options;
        private readonly HttpClient _http = new() { Timeout = RequestTimeout };

        public TranslatorClient(ProxyOptions options)
        {
            _options = options;
        }

        public async Task<string> TranslateAsync(string text, CancellationToken cancellationToken)
        {
            if (!_options.IsConfigured)
            {
                throw new ProxyTranslationException(
                    "El servicio de traducción no está configurado todavía.",
                    StatusCodes.Status503ServiceUnavailable);
            }

            var uri = $"{_options.Endpoint}/translate?api-version={ApiVersion}&from=ko&to=es";

            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            request.Headers.Add("Ocp-Apim-Subscription-Key", _options.Key);
            if (!string.IsNullOrWhiteSpace(_options.Region))
                request.Headers.Add("Ocp-Apim-Subscription-Region", _options.Region);

            var payload = JsonSerializer.Serialize(new[] { new { Text = text } });
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            string body;
            int statusCode;
            string? reasonPhrase;

            try
            {
                using var response = await _http
                    .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                    .ConfigureAwait(false);
                body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                statusCode = (int)response.StatusCode;
                reasonPhrase = response.ReasonPhrase;
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ProxyTranslationException(
                    $"El servicio de traducción no respondió en {RequestTimeout.TotalSeconds:0} segundos.",
                    StatusCodes.Status504GatewayTimeout,
                    ex);
            }
            catch (HttpRequestException ex)
            {
                throw new ProxyTranslationException(
                    "No se pudo conectar con el servicio de traducción.",
                    StatusCodes.Status502BadGateway,
                    ex);
            }

            if (statusCode is < 200 or > 299)
            {
                throw new ProxyTranslationException(
                    $"El servicio de traducción respondió {statusCode} {reasonPhrase}. {DescribeError(body)}",
                    MapUpstreamStatus(statusCode));
            }

            return ParseTranslation(body);
        }

        private static int MapUpstreamStatus(int statusCode) => statusCode switch
        {
            (int)HttpStatusCode.TooManyRequests => StatusCodes.Status503ServiceUnavailable,
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status502BadGateway,
        };

        private static string ParseTranslation(string body)
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;

                if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
                {
                    var first = root.EnumerateArray().First();
                    var translations = first.GetProperty("translations");

                    if (translations.ValueKind == JsonValueKind.Array && translations.GetArrayLength() > 0)
                    {
                        var translated = translations.EnumerateArray().First()
                            .GetProperty("text")
                            .GetString();

                        if (!string.IsNullOrWhiteSpace(translated))
                            return translated;
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                throw new ProxyTranslationException(
                    "La respuesta del servicio de traducción no tiene el formato esperado.",
                    StatusCodes.Status502BadGateway,
                    ex);
            }

            throw new ProxyTranslationException(
                "El servicio de traducción respondió sin texto.",
                StatusCodes.Status502BadGateway);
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
    }
}
