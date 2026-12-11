using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace HanScan.Proxy
{
    /// <summary>
    /// GET /api/health sirve para comprobar que la Function App responde y que
    /// tiene configurada la key del traductor.
    /// </summary>
    public sealed class HealthFunction
    {
        private readonly ProxyOptions _options;

        public HealthFunction(ProxyOptions options)
        {
            _options = options;
        }

        [Function("health")]
        public IActionResult Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "health")] HttpRequest request)
        {
            var configured = _options.IsConfigured;

            return new JsonResult(new HealthResponse
            {
                Status = configured ? "ok" : "degraded",
                Configured = configured,
                Time = DateTimeOffset.UtcNow,
            })
            {
                StatusCode = configured
                    ? StatusCodes.Status200OK
                    : StatusCodes.Status503ServiceUnavailable,
            };
        }
    }

    internal sealed class HealthResponse
    {
        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("configured")]
        public bool Configured { get; set; }

        [JsonPropertyName("time")]
        public DateTimeOffset Time { get; set; }
    }
}
