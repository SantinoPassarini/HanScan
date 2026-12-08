using System.Text;

namespace HanScan.OCR
{
    internal static class HangulTextNormalizer
    {
        /// <summary>
        /// Limpia la salida de Tesseract: colapsa espacios, descarta líneas de
        /// ruido y tokens sin letras en los bordes, y corrige espacios junto a
        /// puntuación. Los espacios entre palabras se conservan porque Tesseract
        /// corre con preserve_interword_spaces=1.
        /// </summary>
        public static string Normalize(OcrResult result)
        {
            if (result is null)
                throw new ArgumentNullException(nameof(result));

            if (string.IsNullOrWhiteSpace(result.Text))
                return string.Empty;

            var lines = result.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var normalizedLines = new List<string>(lines.Length);

            foreach (var rawLine in lines)
            {
                var line = CollapseWhitespace(rawLine);
                if (line.Length == 0)
                    continue;

                // Tesseract a veces inventa líneas enteras a partir de logos o
                // marcas de agua ("로#", "싸느"). Si todas sus palabras salieron
                // con poca confianza, es ruido y no aporta nada.
                if (result.LowConfidenceLines.Contains(OcrResult.LineKey(line)))
                    continue;

                // Sacar tokens sin letras de los bordes descarta prefijos como
                // ". 300" o ". ." sin comerse un precio o un número entre texto.
                line = StripEdgeNoiseTokens(line);
                if (line.Length == 0)
                    continue;

                line = FixPunctuationSpacing(line).Trim();
                if (line.Length == 0)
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

        private static string StripEdgeNoiseTokens(string line)
        {
            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            var start = 0;
            var end = tokens.Length - 1;

            while (start <= end && !HasLetter(tokens[start]))
                start++;

            while (end >= start && !HasLetter(tokens[end]))
                end--;

            if (start > end)
                return string.Empty;

            return string.Join(' ', tokens[start..(end + 1)]);
        }

        private static bool HasLetter(string token)
        {
            foreach (var character in token)
            {
                if (char.IsLetter(character))
                    return true;
            }

            return false;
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

        private static bool IsClosingPunctuation(char character) =>
            character is ',' or '.' or '!' or '?' or ':' or ';' or ')' or ']' or '}' or '»' or '”' or '’'
                or '，' or '。' or '！' or '？' or '：' or '；' or '）' or '］' or '｝' or '》' or '」' or '』';

        private static bool IsOpeningPunctuation(char character) =>
            character is '(' or '[' or '{' or '«' or '“' or '‘'
                or '（' or '［' or '｛' or '《' or '「' or '『';
    }
}
