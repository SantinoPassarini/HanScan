using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace HanScan.OCR
{
    internal sealed class OcrService
    {
        public const int DefaultPageSegmentationMode = 3;

        /// <summary>
        /// Valor centinela que le dice al pipeline que no use un PSM fijo:
        /// pruebe varios y se quede con el mejor (ver <see cref="OcrAutoSelector"/>).
        /// </summary>
        public const int AutoPageSegmentationMode = 0;

        /// <summary>
        /// Una línea se considera ruido solo si *todas* sus palabras quedaron
        /// por debajo de este umbral. Así no se borran sílabas reales que
        /// Tesseract leyó con poca confianza dentro de una línea buena
        /// (por ejemplo, un "떡" con 18 dentro de "떡볶이나").
        /// </summary>
        private const double LowConfidenceThreshold = 50.0;

        private readonly string _tesseractPath;
        private readonly string? _tessdataDir;
        private readonly string _language;

        public OcrService(string? tesseractPath = null, string language = "kor")
        {
            _tesseractPath = string.IsNullOrWhiteSpace(tesseractPath)
                ? ResolveTesseractPath()
                : NormalizeTesseractPath(tesseractPath);
            _tessdataDir = ResolveTessdataDir(_tesseractPath);
            _language = string.IsNullOrWhiteSpace(language) ? "kor" : language;
        }

        public string TesseractPath => _tesseractPath;

        public string Language => _language;

        public OcrResult Recognize(string imagePath, int pageSegmentationMode = DefaultPageSegmentationMode)
        {
            if (string.IsNullOrWhiteSpace(imagePath))
                throw new ArgumentException("Falta la ruta de la imagen.", nameof(imagePath));

            var fullImagePath = Path.GetFullPath(imagePath);
            if (!File.Exists(fullImagePath))
                throw new FileNotFoundException($"No existe la imagen: {fullImagePath}", fullImagePath);

            if (pageSegmentationMode is < 1 or > 13)
                throw new ArgumentOutOfRangeException(
                    nameof(pageSegmentationMode),
                    pageSegmentationMode,
                    "El modo de segmentación (PSM) debe estar entre 1 y 13.");

            // Tesseract escribe el texto y el TSV en archivos. Le damos una base
            // única para poder generar ambos formatos en una sola pasada y no
            // pagar dos veces el costo del OCR.
            var outputBase = Path.Combine(Path.GetTempPath(), $"hanscan-ocr-{Guid.NewGuid():N}");
            var textPath = outputBase + ".txt";
            var tsvPath = outputBase + ".tsv";

            try
            {
                RunTesseract(fullImagePath, outputBase, pageSegmentationMode);

                if (!File.Exists(textPath))
                    throw new InvalidOperationException("Tesseract no generó el archivo de texto esperado.");

                var text = File.ReadAllText(textPath);

                IReadOnlySet<string> lowConfidenceLines = new HashSet<string>(StringComparer.Ordinal);
                double? meanHangulConfidence = null;
                if (File.Exists(tsvPath))
                {
                    var stats = ParseTsv(File.ReadAllText(tsvPath));
                    lowConfidenceLines = stats.LowConfidenceLines;
                    meanHangulConfidence = stats.MeanHangulConfidence;
                }

                return new OcrResult(text, lowConfidenceLines, meanHangulConfidence);
            }
            finally
            {
                TryDelete(textPath);
                TryDelete(tsvPath);
            }
        }

        private void RunTesseract(string imagePath, string outputBase, int pageSegmentationMode)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _tesseractPath,
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardErrorEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            };

            startInfo.ArgumentList.Add(imagePath);
            startInfo.ArgumentList.Add(outputBase);
            startInfo.ArgumentList.Add("-l");
            startInfo.ArgumentList.Add(_language);
            startInfo.ArgumentList.Add("--psm");
            startInfo.ArgumentList.Add(pageSegmentationMode.ToString(CultureInfo.InvariantCulture));
            // En el ZIP portable Tesseract vive en una subcarpeta y no siempre
            // encuentra su tessdata solo; se la indicamos explícitamente.
            if (_tessdataDir is not null)
            {
                startInfo.ArgumentList.Add("--tessdata-dir");
                startInfo.ArgumentList.Add(_tessdataDir);
            }
            // Sin esto Tesseract separa cada sílaba hangul como si fuera una
            // palabra ("그 래 서"). Con esto devuelve los espacios reales.
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add("preserve_interword_spaces=1");
            // Pedimos los dos formatos en la misma ejecución.
            startInfo.ArgumentList.Add("txt");
            startInfo.ArgumentList.Add("tsv");

            using var process = new Process { StartInfo = startInfo };

            try
            {
                if (!process.Start())
                    throw new InvalidOperationException("No se pudo iniciar el proceso de Tesseract.");
            }
            catch (Win32Exception ex)
            {
                throw new InvalidOperationException(
                    $"No se pudo ejecutar Tesseract en '{_tesseractPath}'. Verificá la ruta con --tesseract.",
                    ex);
            }

            // No redirigimos stdout porque Tesseract ahora escribe a archivos.
            // Leer stderr hasta el final evita dejar el pipe bloqueado.
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                var detail = error.Trim();
                throw new InvalidOperationException(
                    $"Tesseract terminó con código {process.ExitCode}." +
                    (string.IsNullOrEmpty(detail) ? string.Empty : $" Detalle: {detail}"));
            }
        }

        /// <summary>
        /// Lee el TSV una sola vez y devuelve dos cosas: las claves de las
        /// líneas donde todas las palabras tienen baja confianza (para
        /// descartar ruido) y la confianza media de las palabras con hangul
        /// (para el selector automático de PSM). La clave de línea es el texto
        /// sin espacios, así "나 도" y "나도" cuentan como la misma línea.
        /// </summary>
        private static TsvStats ParseTsv(string tsv)
        {
            var allLowByKey = new Dictionary<string, bool>(StringComparer.Ordinal);

            string? currentLineId = null;
            var lineKey = new StringBuilder();
            var lineAllLow = true;
            var lineHasWords = false;

            var hangulConfidenceSum = 0.0;
            var hangulWordCount = 0;

            void FlushLine()
            {
                if (lineHasWords)
                {
                    var key = lineKey.ToString();
                    allLowByKey[key] = allLowByKey.TryGetValue(key, out var previous)
                        ? previous && lineAllLow
                        : lineAllLow;
                }

                lineKey.Clear();
                lineAllLow = true;
                lineHasWords = false;
            }

            foreach (var rawLine in tsv.Split('\n'))
            {
                var columns = rawLine.TrimEnd('\r').Split('\t');
                if (columns.Length < 12 || columns[0] != "5")
                    continue;

                var word = columns[11];
                if (word.Length == 0)
                    continue;

                if (!double.TryParse(
                        columns[10],
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out var confidence))
                {
                    continue;
                }

                // Una línea del TSV se identifica por página, bloque, párrafo y
                // número de línea. Los niveles superiores (página, bloque, etc.)
                // no nos interesan.
                var lineId = string.Join('\t', columns[1], columns[2], columns[3], columns[4]);
                if (currentLineId is not null && lineId != currentLineId)
                    FlushLine();

                currentLineId = lineId;
                lineKey.Append(OcrResult.LineKey(word));
                lineHasWords = true;

                if (confidence >= LowConfidenceThreshold)
                    lineAllLow = false;

                // La confianza -1 significa "sin dato"; no la promediamos.
                if (confidence >= 0 && HasHangul(word))
                {
                    hangulConfidenceSum += confidence;
                    hangulWordCount++;
                }
            }

            FlushLine();

            var lowConfidenceLines = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in allLowByKey)
            {
                if (pair.Value)
                    lowConfidenceLines.Add(pair.Key);
            }

            double? meanHangulConfidence = hangulWordCount > 0
                ? hangulConfidenceSum / hangulWordCount
                : null;

            return new TsvStats(lowConfidenceLines, meanHangulConfidence);
        }

        private static bool HasHangul(string word)
        {
            foreach (var character in word)
            {
                if (character is >= '\uAC00' and <= '\uD7A3')
                    return true;
            }

            return false;
        }

        private readonly record struct TsvStats(
            IReadOnlySet<string> LowConfidenceLines,
            double? MeanHangulConfidence);

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // Un temporal que no se pudo borrar no debe romper el resultado.
            }
            catch (UnauthorizedAccessException)
            {
                // Idem: lo limpiará el sistema más adelante.
            }
        }

        private static string NormalizeTesseractPath(string path)
        {
            var trimmed = path.Trim().Trim('"');

            if (trimmed.Contains(Path.DirectorySeparatorChar) ||
                trimmed.Contains(Path.AltDirectorySeparatorChar) ||
                Path.IsPathRooted(trimmed))
            {
                return Path.GetFullPath(trimmed);
            }

            return trimmed;
        }

        private static string ResolveTesseractPath()
        {
            // Primero la copia que viaja en el ZIP portable, en tesseract\.
            var bundled = FindBundledTesseract();
            if (bundled is not null)
                return bundled;

            var fromEnvironment = Environment.GetEnvironmentVariable("TESSERACT_PATH");
            if (!string.IsNullOrWhiteSpace(fromEnvironment) && File.Exists(fromEnvironment))
                return Path.GetFullPath(fromEnvironment);

            var fromPath = FindOnPath("tesseract.exe");
            if (fromPath is not null)
                return fromPath;

            var candidates = new[]
            {
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "Tesseract-OCR",
                    "tesseract.exe"),
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    "Tesseract-OCR",
                    "tesseract.exe"),
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                    return candidate;
            }

            throw new FileNotFoundException(
                "No se encontró tesseract.exe. Usá la copia incluida en la carpeta " +
                "tesseract\\, agregalo al PATH o pasá la ruta con --tesseract <ruta>.");
        }

        /// <summary>
        /// Tesseract que viaja dentro del ZIP, en la carpeta <c>tesseract\</c>
        /// junto al ejecutable. En un publish single-file,
        /// <see cref="AppContext.BaseDirectory"/> es la carpeta del .exe.
        /// </summary>
        private static string? FindBundledTesseract()
        {
            var baseDirectory = AppContext.BaseDirectory;
            if (string.IsNullOrWhiteSpace(baseDirectory))
                return null;

            var candidate = Path.Combine(baseDirectory, "tesseract", "tesseract.exe");
            return File.Exists(candidate) ? Path.GetFullPath(candidate) : null;
        }

        /// <summary>
        /// Carpeta tessdata que acompaña al tesseract.exe resuelto (la del
        /// bundle portable o la de una instalación normal). Si el usuario
        /// definió TESSDATA_PREFIX, se respeta esa elección y no se pasa el
        /// argumento.
        /// </summary>
        private static string? ResolveTessdataDir(string tesseractPath)
        {
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TESSDATA_PREFIX")))
                return null;

            var directory = Path.GetDirectoryName(tesseractPath);
            if (string.IsNullOrEmpty(directory))
                return null;

            var candidate = Path.Combine(directory, "tessdata");
            return Directory.Exists(candidate) ? candidate : null;
        }

        private static string? FindOnPath(string fileName)
        {
            var path = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(path))
                return null;

            foreach (var entry in path.Split(
                         Path.PathSeparator,
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    var candidate = Path.Combine(entry.Trim('"'), fileName);
                    if (File.Exists(candidate))
                        return candidate;
                }
                catch (ArgumentException)
                {
                    // Ignorar entradas malformadas del PATH.
                }
            }

            return null;
        }
    }
}
