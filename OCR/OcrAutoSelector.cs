namespace HanScan.OCR
{
    /// <summary>
    /// Corre Tesseract con varios modos de segmentación y se queda con el
    /// resultado que mejor leyó el hangul. Resuelve el problema de que no hay un
    /// único PSM bueno: el 3 va bien en texto libre, el 6 en bloques, el 7 en
    /// una sola frase y el 8 en una sola palabra. El puntaje premia la limpieza
    /// (proporción de hangul sobre ruido) y la confianza; ante lecturas
    /// parecidas gana la que trajo más hangul, para no quedarse con media frase.
    /// </summary>
    internal sealed class OcrAutoSelector
    {
        private const double FallbackConfidence = 70.0;

        /// <summary>
        /// El PSM 8 lee "una sola palabra", así que puede devolver una palabra
        /// con confianza alta y comerse el resto de una frase. Solo lo dejamos
        /// competir si no leyó mucho menos hangul que el mejor de los demás
        /// modos; así sigue sirviendo para capturas de una palabra suelta.
        /// </summary>
        private const double SingleWordMinCoverage = 0.6;

        /// <summary>
        /// Un candidato es "limpio" si casi todo lo que leyó es hangul o
        /// puntuación normal. Se usa para medir la cobertura del PSM 8 contra
        /// lecturas confiables y no contra texto basura que alucinó mucho.
        /// </summary>
        private const double CleanEnough = 0.85;

        private static readonly int[] CandidateModes = { 3, 6, 7, 8 };

        private readonly OcrService _ocr;

        public OcrAutoSelector(OcrService ocr)
        {
            _ocr = ocr ?? throw new ArgumentNullException(nameof(ocr));
        }

        public OcrResult Recognize(string imagePath)
        {
            var results = new OcrResult?[CandidateModes.Length];
            var failures = new Exception?[CandidateModes.Length];

            Parallel.For(0, CandidateModes.Length, index =>
            {
                try
                {
                    results[index] = _ocr.Recognize(imagePath, CandidateModes[index]);
                }
                catch (Exception ex)
                {
                    failures[index] = ex;
                }
            });

            var scored = new List<Candidate>(CandidateModes.Length);
            for (var index = 0; index < CandidateModes.Length; index++)
            {
                if (results[index] is not null)
                    scored.Add(Candidate.Evaluate(CandidateModes[index], results[index]!));
            }

            if (scored.Count == 0)
            {
                // Todos fallaron (por ejemplo, no se encontró Tesseract). Es más
                // útil mostrar ese error que un "no se detectó texto".
                throw failures.FirstOrDefault(failure => failure is not null)
                    ?? new InvalidOperationException("Tesseract no devolvió ningún resultado.");
            }

            var winner = SelectWinner(scored);
            LogScores(scored, winner);
            return winner.Result;
        }

        private static Candidate SelectWinner(IReadOnlyList<Candidate> candidates)
        {
            // Solo compiten los que realmente leyeron hangul.
            var valid = candidates.Where(candidate => candidate.Hangul > 0).ToList();
            if (valid.Count == 0)
            {
                // Sin hangul no hay ganador claro: devolvemos el texto más largo
                // (útil sobre todo con --raw) en vez de una cadena vacía.
                return candidates
                    .OrderByDescending(candidate => candidate.Result.Text.Trim().Length)
                    .First();
            }

            // Gana el mejor puntaje. El desempate por cantidad de hangul y
            // confianza cubre el caso de dos lecturas parecidas: nos quedamos
            // con la que leyó más texto. No hace falta una guarda de cobertura
            // general: un modo que se come media frase suele quedar con menos
            // confianza y pierde en el puntaje.
            //
            // La excepción es el PSM 8 (una sola palabra), que sí puede leer
            // poco y ganar por confianza. Solo lo dejamos competir si no leyó
            // mucho menos hangul que el resto.
            var cleanCandidates = valid
                .Where(candidate => candidate.Cleanliness >= CleanEnough)
                .ToList();
            var coverageUniverse = cleanCandidates.Count > 0 ? cleanCandidates : valid;
            var maxHangul = coverageUniverse.Max(candidate => candidate.Hangul);

            return valid
                .Where(candidate =>
                    candidate.Psm != 8 ||
                    candidate.Hangul >= maxHangul * SingleWordMinCoverage)
                .OrderByDescending(candidate => candidate.Score)
                .ThenByDescending(candidate => candidate.Hangul)
                .ThenByDescending(candidate => candidate.Confidence)
                .First();
        }

        /// <summary>
        /// Diagnóstico opcional para calibrar: con la variable de entorno
        /// HANSCAN_DEBUG_PSM definida se imprime el puntaje de cada modo y cuál
        /// ganó. Sin la variable no imprime nada.
        /// </summary>
        private static void LogScores(IReadOnlyList<Candidate> candidates, Candidate winner)
        {
            if (Environment.GetEnvironmentVariable("HANSCAN_DEBUG_PSM") is null)
                return;

            foreach (var candidate in candidates.OrderBy(candidate => candidate.Psm))
            {
                Console.Error.WriteLine(
                    $"PSM {candidate.Psm}: hangul={candidate.Hangul} ruido={candidate.Noise} " +
                    $"limpieza={candidate.Cleanliness:0.000} conf={candidate.Confidence:0.0} " +
                    $"puntaje={candidate.Score:0.0}");
            }

            Console.Error.WriteLine($"PSM elegido: {winner.Psm}");
        }

        private readonly record struct Candidate(
            int Psm,
            OcrResult Result,
            int Hangul,
            int Noise,
            double Cleanliness,
            double Confidence,
            double Score)
        {
            public static Candidate Evaluate(int psm, OcrResult result)
            {
                var hangul = 0;
                var noise = 0;

                foreach (var character in result.Text)
                {
                    if (IsHangul(character))
                        hangul++;
                    else if (IsNeutral(character))
                        continue;
                    else
                        noise++;
                }

                var total = hangul + noise;
                var cleanliness = total == 0 ? 0 : (double)hangul / total;

                // Si Tesseract devolvió texto pero no confianza (pasa a veces con
                // el PSM 3), no castigamos el resultado a cero: usamos un valor
                // neutro para que un texto limpio no pierda por falta de dato.
                var confidence = result.MeanHangulConfidence ?? FallbackConfidence;

                // El cuadrado de la limpieza le da más peso que la cantidad: un
                // texto limpio y corto gana a uno largo lleno de símbolos.
                var score = cleanliness * cleanliness * confidence;

                return new Candidate(psm, result, hangul, noise, cleanliness, confidence, score);
            }

            private static bool IsHangul(char character) =>
                character is >= '\uAC00' and <= '\uD7A3';

            private static bool IsNeutral(char character)
            {
                if (char.IsWhiteSpace(character))
                    return true;

                // Números y letras latinas cuentan como ruido: cuando se busca
                // coreano, lo que Tesseract inventa en una captura ilegible
                // suele ser justamente eso. Una frase con un "2024" o "BTS"
                // real tiene tanto hangul alrededor que un poco de ruido no
                // cambia el resultado.
                //
                // Puntuación habitual de una oración, en ASCII y en ancho completo.
                return character is
                    '.' or ',' or '!' or '?' or ';' or ':' or '\'' or '"' or '-' or
                    '(' or ')' or '[' or ']' or '{' or '}' or '/' or '·' or
                    '\u2026' or '\u2014' or '\u2013' or '\u2018' or '\u2019' or
                    '\u201C' or '\u201D' or '\u00AB' or '\u00BB' or
                    '\u3002' or '\u3001' or '\uFF0C' or '\uFF01' or '\uFF1F' or
                    '\uFF1A' or '\uFF1B' or '\uFF08' or '\uFF09' or '\u300A' or
                    '\u300B' or '\u300C' or '\u300D' or '\u300E' or '\u300F';
            }
        }
    }
}
