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

        // Batchim compuestos con sus dos consonantes.
        // Romanization.NET 0.9.5 no los tiene en el diccionario de finales
        // (solo consonantes simples), así que hay que separarlos antes de
        // llamarla o lanza KeyNotFoundException.
        private static readonly Dictionary<char, (char First, char Second)> CompositeFinals = new()
        {
            ['ㄳ'] = ('ㄱ', 'ㅅ'),
            ['ㄵ'] = ('ㄴ', 'ㅈ'),
            ['ㄶ'] = ('ㄴ', 'ㅎ'),
            ['ㄺ'] = ('ㄹ', 'ㄱ'),
            ['ㄻ'] = ('ㄹ', 'ㅁ'),
            ['ㄼ'] = ('ㄹ', 'ㅂ'),
            ['ㄽ'] = ('ㄹ', 'ㅅ'),
            ['ㄾ'] = ('ㄹ', 'ㅌ'),
            ['ㄿ'] = ('ㄹ', 'ㅍ'),
            ['ㅀ'] = ('ㄹ', 'ㅎ'),
            ['ㅄ'] = ('ㅂ', 'ㅅ'),
        };

        // Cómo se pronuncia el batchim compuesto antes de una consonante
        // o al final de la palabra (la segunda consonante no suena).
        private static readonly Dictionary<char, char> FinalPronunciations = new()
        {
            ['ㄳ'] = 'ㄱ',
            ['ㄵ'] = 'ㄴ',
            ['ㄶ'] = 'ㄴ',
            ['ㄺ'] = 'ㄱ',
            ['ㄻ'] = 'ㅁ',
            ['ㄼ'] = 'ㄹ',
            ['ㄽ'] = 'ㄹ',
            ['ㄾ'] = 'ㄹ',
            ['ㄿ'] = 'ㅂ',
            ['ㅀ'] = 'ㄹ',
            ['ㅄ'] = 'ㅂ',
        };

        // Tablas de jamo para recomponer sílabas.
        // Una sílaba es 0xAC00 + inicial * 588 + medial * 28 + final.
        private static readonly char[] InitialJamo =
        {
            'ㄱ', 'ㄲ', 'ㄴ', 'ㄷ', 'ㄸ', 'ㄹ', 'ㅁ', 'ㅂ', 'ㅃ', 'ㅅ',
            'ㅆ', 'ㅇ', 'ㅈ', 'ㅉ', 'ㅊ', 'ㅋ', 'ㅌ', 'ㅍ', 'ㅎ',
        };

        private static readonly char[] MedialJamo =
        {
            'ㅏ', 'ㅐ', 'ㅑ', 'ㅒ', 'ㅓ', 'ㅔ', 'ㅕ', 'ㅖ', 'ㅗ', 'ㅘ', 'ㅙ',
            'ㅚ', 'ㅛ', 'ㅜ', 'ㅝ', 'ㅞ', 'ㅟ', 'ㅠ', 'ㅡ', 'ㅢ', 'ㅣ',
        };

        // La posición 0 significa que la sílaba no tiene batchim.
        private static readonly char?[] FinalJamo =
        {
            null, 'ㄱ', 'ㄲ', 'ㄳ', 'ㄴ', 'ㄵ', 'ㄶ', 'ㄷ', 'ㄹ',
            'ㄺ', 'ㄻ', 'ㄼ', 'ㄽ', 'ㄾ', 'ㄿ', 'ㅀ', 'ㅁ', 'ㅂ',
            'ㅄ', 'ㅅ', 'ㅆ', 'ㅇ', 'ㅈ', 'ㅊ', 'ㅋ', 'ㅌ', 'ㅍ', 'ㅎ',
        };

        private const char HangulBase = '\uAC00';
        private const int MedialCount = 21;
        private const int FinalCount = 28;

        /// <summary>
        /// Convierte hangul a alfabeto latino. El texto que no es hangul
        /// (espacios, signos, latín) pasa sin cambios.
        /// Devuelve null si la librería falla con algo no contemplado, para
        /// que el llamador omita la romanización y siga con la traducción.
        /// </summary>
        public static string? ToLatin(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            try
            {
                return System.Process(PrepareForLibrary(text));
            }
            catch (Exception)
            {
                // La romanización es un extra: nunca debe tumbar el OCR ni
                // la traducción.
                return null;
            }
        }

        /// <summary>
        /// Romanization.NET 0.9.5 descompone la sílaba y busca el batchim en
        /// un diccionario que solo tiene consonantes simples. Con un batchim
        /// compuesto (ㄳ, ㄵ, ㄶ, ㄺ, ㄻ, ㄼ, ㄽ, ㄾ, ㄿ, ㅀ, ㅄ) lanza
        /// KeyNotFoundException.
        ///
        /// Acá se reescribe el texto según su pronunciación antes de pasarlo
        /// a la librería. El coreano que se muestra y el que se traduce no se
        /// tocan; esto es solo para el romanizador:
        /// - Antes de vocal, el batchim se separa y la segunda consonante pasa
        ///   al inicio de la sílaba siguiente (없어 → 업서).
        /// - ㄶ y ㅀ pierden la ㅎ antes de vocal (않아 → 안아, 싫어 → 시러).
        /// - Antes de consonante o al final queda la consonante que suena
        ///   (없든지 → 업든지, 닭 → 닥).
        /// </summary>
        private static string PrepareForLibrary(string text)
        {
            var characters = text.ToCharArray();

            for (var i = 0; i < characters.Length; i++)
            {
                if (!TryDecompose(characters[i], out var initial, out var medial, out var finalIndex))
                    continue;

                var finalJamo = FinalJamo[finalIndex];
                if (finalJamo is null ||
                    !CompositeFinals.TryGetValue(finalJamo.Value, out var pair))
                {
                    continue;
                }

                // La sílaba siguiente empieza con vocal si su inicial es ㅇ.
                var nextStartsVowel =
                    i + 1 < characters.Length &&
                    TryDecompose(characters[i + 1], out var nextInitial, out _, out _) &&
                    nextInitial == InitialIndex('ㅇ');

                if (!nextStartsVowel || pair.Second == 'ㅎ')
                {
                    characters[i] = Compose(
                        initial,
                        medial,
                        FinalIndex(FinalPronunciations[finalJamo.Value]));
                    continue;
                }

                // Liaison: la primera consonante queda como batchim y la
                // segunda pasa a ser el inicio de la sílaba siguiente.
                characters[i] = Compose(initial, medial, FinalIndex(pair.First));
                characters[i + 1] = WithInitial(characters[i + 1], pair.Second);
            }

            return new string(characters);
        }

        private static bool TryDecompose(
            char syllable,
            out int initial,
            out int medial,
            out int final)
        {
            initial = medial = final = 0;

            var code = syllable - HangulBase;
            if (code < 0 || code >= InitialJamo.Length * MedialCount * FinalCount)
                return false;

            final = code % FinalCount;
            initial = code / (MedialCount * FinalCount);
            medial = code % (MedialCount * FinalCount) / FinalCount;
            return true;
        }

        private static char Compose(int initial, int medial, int finalIndex)
            => (char)(HangulBase + initial * MedialCount * FinalCount + medial * FinalCount + finalIndex);

        private static char WithInitial(char syllable, char initialJamo)
        {
            if (!TryDecompose(syllable, out _, out var medial, out var finalIndex))
                return syllable;

            return Compose(InitialIndex(initialJamo), medial, finalIndex);
        }

        private static int InitialIndex(char jamo) => Array.IndexOf(InitialJamo, jamo);

        private static int FinalIndex(char jamo) => Array.IndexOf(FinalJamo, (char?)jamo);
    }
}
