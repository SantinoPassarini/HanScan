using Romanization;

namespace HanScan.Translation
{
    /// <summary>
    /// Romanización Revisada del Coreano (RR) calculada localmente.
    /// No usa red ni la API de Azure.
    /// </summary>
    internal static class Romanizer
    {
        private static readonly Korean.RevisedRomanization System = new();

        /// <summary>
        /// Convierte hangul a alfabeto latino. El texto que no es hangul
        /// (espacios, signos, latín) pasa sin cambios.
        /// </summary>
        public static string ToLatin(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            return System.Process(text);
        }
    }
}
