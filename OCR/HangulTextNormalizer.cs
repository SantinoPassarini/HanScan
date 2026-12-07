using System.Text;

namespace HanScan.OCR
{
    internal static class HangulTextNormalizer
    {
        /// <summary>
        /// Limpia la salida de Tesseract: colapsa espacios, une sílabas hangul
        /// que el OCR separó, corrige espacios junto a puntuación y descarta
        /// líneas compuestas solo por símbolos.
        /// </summary>
        public static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var normalizedLines = new List<string>(lines.Length);

            foreach (var rawLine in lines)
            {
                var line = CollapseWhitespace(rawLine);
                if (line.Length == 0)
                    continue;

                line = JoinSingleSyllableRuns(line);
                line = FixPunctuationSpacing(line).Trim();

                if (IsJunkLine(line))
                    continue;

                normalizedLines.Add(line);
            }

            return string.Join(Environment.NewLine, normalizedLines);
        }

        private static string CollapseWhitespace(string value)
        {
            var builder = new StringBuilder(value.Length);
            var previousWasWhitespace = false;

            foreach (var character in value)
            {
                var isWhitespace = char.IsWhiteSpace(character) || character == '\u00A0';
                if (isWhitespace)
                {
                    if (!previousWasWhitespace)
                        builder.Append(' ');

                    previousWasWhitespace = true;
                    continue;
                }

                builder.Append(character);
                previousWasWhitespace = false;
            }

            return builder.ToString().Trim();
        }

        /// <summary>
        /// Tesseract suele separar cada sílaba hangul como si fuera una palabra
        /// ("그 래 서"). Unimos las secuencias de sílabas sueltas para acercarnos
        /// al texto original. No reconstruye los límites reales entre palabras.
        /// </summary>
        private static string JoinSingleSyllableRuns(string line)
        {
            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2)
                return line;

            var result = new List<string>(tokens.Length);
            var index = 0;

            while (index < tokens.Length)
            {
                if (!IsSingleSyllable(tokens[index]))
                {
                    result.Add(tokens[index]);
                    index++;
                    continue;
                }

                var run = new StringBuilder();
                while (index < tokens.Length && IsSingleSyllable(tokens[index]))
                {
                    run.Append(tokens[index]);
                    index++;
                }

                result.Add(run.ToString());
            }

            return string.Join(' ', result);
        }

        private static string FixPunctuationSpacing(string line)
        {
            var withoutSpaceBefore = new StringBuilder(line.Length);
            for (var i = 0; i < line.Length; i++)
            {
                if (line[i] == ' ' && i + 1 < line.Length && IsClosingPunctuation(line[i + 1]))
                    continue;

                withoutSpaceBefore.Append(line[i]);
            }

            var text = withoutSpaceBefore.ToString();
            var withoutSpaceAfter = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                withoutSpaceAfter.Append(text[i]);

                if (IsOpeningPunctuation(text[i]) && i + 1 < text.Length && text[i + 1] == ' ')
                    i++;
            }

            return withoutSpaceAfter.ToString();
        }

        /// <summary>
        /// Indica si el texto tiene al menos una sílaba hangul. Sirve para no
        /// mandar a traducir basura del OCR (solo números o símbolos).
        /// </summary>
        public static bool ContainsHangul(string text)
        {
            foreach (var character in text)
            {
                if (IsHangulSyllable(character))
                    return true;
            }

            return false;
        }

        private static bool IsJunkLine(string line)
        {
            foreach (var character in line)
            {
                if (char.IsLetterOrDigit(character))
                    return false;
            }

            return true;
        }

        private static bool IsSingleSyllable(string token) =>
            token.Length == 1 && IsHangulSyllable(token[0]);

        private static bool IsHangulSyllable(char character) =>
            character is >= '\uAC00' and <= '\uD7A3';

        private static bool IsClosingPunctuation(char character) =>
            character is ',' or '.' or '!' or '?' or ':' or ';' or ')' or ']' or '}' or '»' or '”' or '’'
                or '，' or '。' or '！' or '？' or '：' or '；' or '）' or '］' or '｝' or '》' or '」' or '』';

        private static bool IsOpeningPunctuation(char character) =>
            character is '(' or '[' or '{' or '«' or '“' or '‘'
                or '（' or '［' or '｛' or '《' or '「' or '『';
    }
}
