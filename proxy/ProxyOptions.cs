namespace HanScan.Proxy
{
    /// <summary>
    /// Configuración del proxy, leída de variables de entorno (local.settings.json
    /// en desarrollo y App Settings en Azure). La key nunca se escribe en el código.
    /// </summary>
    public sealed class ProxyOptions
    {
        public const string DefaultEndpoint = "https://api.cognitive.microsofttranslator.com";

        public string? Key { get; init; }

        public string Region { get; init; } = string.Empty;

        public string Endpoint { get; init; } = DefaultEndpoint;

        public int MaxTextLength { get; init; } = 2_000;

        public int RequestsPerMinute { get; init; } = 20;

        public int MaxCharactersPerDay { get; init; } = 200_000;

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Key);

        public static ProxyOptions FromEnvironment() => new()
        {
            Key = Environment.GetEnvironmentVariable("TRANSLATOR_KEY")?.Trim(),
            Region = Environment.GetEnvironmentVariable("TRANSLATOR_REGION")?.Trim() ?? string.Empty,
            Endpoint = ResolveEndpoint(Environment.GetEnvironmentVariable("TRANSLATOR_ENDPOINT")),
            MaxTextLength = ReadInt("MAX_TEXT_LENGTH", 2_000, 1, 10_000),
            RequestsPerMinute = ReadInt("RATE_LIMIT_PER_MINUTE", 20, 1, 1_000),
            MaxCharactersPerDay = ReadInt("MAX_CHARS_PER_DAY", 200_000, 1_000, 10_000_000),
        };

        private static string ResolveEndpoint(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return DefaultEndpoint;

            var candidate = raw.Trim().TrimEnd('/');
            return Uri.TryCreate(candidate, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                ? candidate
                : DefaultEndpoint;
        }

        private static int ReadInt(string name, int defaultValue, int min, int max)
        {
            var raw = Environment.GetEnvironmentVariable(name);
            return int.TryParse(raw, out var value)
                ? Math.Clamp(value, min, max)
                : defaultValue;
        }
    }
}
