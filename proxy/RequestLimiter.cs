using System.Collections.Concurrent;

namespace HanScan.Proxy
{
    /// <summary>
    /// Límites en memoria para que el endpoint público no se use como traductor
    /// gratuito: cuota por IP por minuto y presupuesto diario de caracteres.
    /// Al reiniciar la instancia los contadores se reinician; es una primera
    /// barrera, no un sistema de cuotas exacto.
    /// </summary>
    public sealed class RequestLimiter
    {
        private readonly ProxyOptions _options;
        private readonly ConcurrentDictionary<string, MinuteWindow> _windows = new(StringComparer.Ordinal);
        private readonly object _dailyLock = new();

        private DateOnly _dailyDate = DateOnly.FromDateTime(DateTime.UtcNow);
        private int _dailyCharacters;
        private int _requestsSinceCleanup;

        public RequestLimiter(ProxyOptions options)
        {
            _options = options;
        }

        public LimitDecision Acquire(string clientId, int characters)
        {
            var now = DateTimeOffset.UtcNow;
            var currentMinute = now.ToUnixTimeSeconds() / 60;

            var window = _windows.GetOrAdd(clientId, _ => new MinuteWindow());
            lock (window)
            {
                if (window.Minute != currentMinute)
                {
                    window.Minute = currentMinute;
                    window.Count = 0;
                }

                if (window.Count >= _options.RequestsPerMinute)
                {
                    var retry = TimeSpan.FromSeconds(60 - (now.ToUnixTimeSeconds() % 60));
                    return LimitDecision.Denied(
                        "Demasiadas solicitudes. Esperá un momento y volvé a intentar.",
                        retry);
                }

                window.Count++;
            }

            lock (_dailyLock)
            {
                var today = DateOnly.FromDateTime(now.UtcDateTime);
                if (_dailyDate != today)
                {
                    _dailyDate = today;
                    _dailyCharacters = 0;
                }

                if (_dailyCharacters + characters > _options.MaxCharactersPerDay)
                {
                    var nextMidnight = now.UtcDateTime.Date.AddDays(1);
                    return LimitDecision.Denied(
                        "Se alcanzó el límite diario del servicio de traducción. Probá mañana.",
                        nextMidnight - now.UtcDateTime);
                }

                _dailyCharacters += characters;
            }

            if (++_requestsSinceCleanup >= 200)
            {
                _requestsSinceCleanup = 0;
                Cleanup(currentMinute);
            }

            return LimitDecision.Allow();
        }

        private void Cleanup(long currentMinute)
        {
            foreach (var pair in _windows)
            {
                if (pair.Value.Minute < currentMinute - 1)
                    _windows.TryRemove(pair.Key, out _);
            }
        }

        private sealed class MinuteWindow
        {
            public long Minute;
            public int Count;
        }
    }

    public readonly record struct LimitDecision(bool Allowed, string? Reason, TimeSpan RetryAfter)
    {
        public static LimitDecision Allow() => new(true, null, TimeSpan.Zero);

        public static LimitDecision Denied(string reason, TimeSpan retryAfter) => new(false, reason, retryAfter);
    }
}
