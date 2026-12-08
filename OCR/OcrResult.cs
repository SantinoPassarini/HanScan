using System.Text;

namespace HanScan.OCR
{
    /// <summary>
    /// Resultado del OCR: el texto tal como lo devolvió Tesseract (con los
    /// espacios preservados) y las líneas que salieron con poca confianza.
    /// </summary>
    internal sealed class OcrResult
    {
        public OcrResult(
            string text,
            IReadOnlySet<string> lowConfidenceLines,
            double? meanHangulConfidence = null)
        {
            Text = text;
            LowConfidenceLines = lowConfidenceLines;
            MeanHangulConfidence = meanHangulConfidence;
        }

        public string Text { get; }

        /// <summary>
        /// Claves de las líneas donde todas las palabras fueron poco confiables.
        /// </summary>
        public IReadOnlySet<string> LowConfidenceLines { get; }

        /// <summary>
        /// Confianza media de las palabras que contienen hangul, de 0 a 100.
        /// Es null cuando el TSV no trae palabras (a veces Tesseract devuelve
        /// texto pero ningún dato de confianza). El selector automático lo usa
        /// para puntuar cada modo de segmentación.
        /// </summary>
        public double? MeanHangulConfidence { get; }

        /// <summary>
        /// Clave para comparar una línea del texto con su versión del TSV: sin
        /// espacios, así "나 도" y "나도" cuentan como la misma línea.
        /// </summary>
        public static string LineKey(string text)
        {
            var builder = new StringBuilder(text.Length);
            foreach (var character in text)
            {
                if (!char.IsWhiteSpace(character))
                    builder.Append(character);
            }

            return builder.ToString();
        }
    }
}
