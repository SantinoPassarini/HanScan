using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace HanScan.Proxy
{
    /// <summary>
    /// POST /api/translate recibe { "text": "..." } y devuelve la traducción
    /// de coreano a español. No registra el texto recibido.
    /// </summary>
    public sealed class TranslateFunction
    {
        private const int MaxBodyBytes = 16 * 1024;
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly ProxyOptions _options;
        private readonly TranslatorClient _translator;
        private readonly RequestLimiter _limiter;
        private readonly ILogger<TranslateFunction> _logger;

        public TranslateFunction(
            ProxyOptions options,
            TranslatorClient translator,
            RequestLimiter limiter,
            ILogger<TranslateFunction> logger)
        {
            _options = options;
            _translator = translator;
            _limiter = limiter;
            _logger = logger;
        }

        [Function("translate")]
        public async Task<IActionResult> Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "translate")] HttpRequest request,
            CancellationToken cancellationToken)
        {
            var started = System.Diagnostics.Stopwatch.StartNew();

            if (request.ContentLength is > MaxBodyBytes)
                return Error(request, StatusCodes.Status413PayloadTooLarge, "El cuerpo de la solicitud es demasiado grande.");

            if (!request.HasJsonContentType())
                return Error(request, StatusCodes.Status415UnsupportedMediaType, "La solicitud debe ser JSON (application/json).");

            TranslateRequest? payload;
            try
            {
                payload = await request.ReadFromJsonAsync<TranslateRequest>(JsonOptions, cancellationToken);
            }
            catch (JsonException)
            {
                return Error(request, StatusCodes.Status400BadRequest, "El cuerpo no es JSON válido.");
            }
            catch (BadHttpRequestException)
            {
                return Error(request, StatusCodes.Status400BadRequest, "No se pudo leer el cuerpo de la solicitud.");
            }

            var text = payload?.Text?.Trim();
            if (string.IsNullOrEmpty(text))
                return Error(request, StatusCodes.Status400BadRequest, "Falta el campo text.");

            if (text.Length > _options.MaxTextLength)
            {
                return Error(
                    request,
                    StatusCodes.Status400BadRequest,
                    $"El texto supera el máximo de {_options.MaxTextLength} caracteres.");
            }

            var decision = _limiter.Acquire(GetClientId(request), text.Length);
            if (!decision.Allowed)
            {
                return Error(
                    request,
                    StatusCodes.Status429TooManyRequests,
                    decision.Reason ?? "Demasiadas solicitudes.",
                    decision.RetryAfter);
            }

            try
            {
                var translation = await _translator.TranslateAsync(text, cancellationToken);
                _logger.LogInformation(
                    "Traducción completada: {Characters} caracteres en {Elapsed} ms.",
                    text.Length,
                    started.ElapsedMilliseconds);

                return new OkObjectResult(new TranslateResponse { Translation = translation });
            }
            catch (ProxyTranslationException ex)
            {
                _logger.LogWarning(
                    "Error de traducción: estado {Status} en {Elapsed} ms.",
                    ex.StatusCode,
                    started.ElapsedMilliseconds);

                return Error(request, ex.StatusCode, ex.Message);
            }
        }

        private static string GetClientId(HttpRequest request)
        {
            var forwarded = request.Headers["X-Forwarded-For"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(forwarded))
            {
                var first = forwarded.Split(',')[0].Trim();
                if (first.Length > 0)
                    return first.Length <= 64 ? first : first[..64];
            }

            return request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        }

        private static IActionResult Error(
            HttpRequest request,
            int statusCode,
            string message,
            TimeSpan? retryAfter = null)
        {
            if (retryAfter is { } retry)
            {
                var seconds = Math.Max(1, (int)Math.Ceiling(retry.TotalSeconds));
                request.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            }

            return new ObjectResult(new ErrorResponse { Error = message }) { StatusCode = statusCode };
        }
    }

    internal sealed class TranslateRequest
    {
        [JsonPropertyName("text")]
        public string? Text { get; set; }
    }

    internal sealed class TranslateResponse
    {
        [JsonPropertyName("translation")]
        public string Translation { get; set; } = string.Empty;

        [JsonPropertyName("from")]
        public string From { get; set; } = "ko";

        [JsonPropertyName("to")]
        public string To { get; set; } = "es";
    }

    internal sealed class ErrorResponse
    {
        [JsonPropertyName("error")]
        public string Error { get; set; } = string.Empty;
    }
}
