using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace HanScan.OCR
{
    internal sealed class OcrService
    {
        public const int DefaultPageSegmentationMode = 3;

        private readonly string _tesseractPath;
        private readonly string _language;

        public OcrService(string? tesseractPath = null, string language = "kor")
        {
            _tesseractPath = string.IsNullOrWhiteSpace(tesseractPath)
                ? ResolveTesseractPath()
                : NormalizeTesseractPath(tesseractPath);
            _language = string.IsNullOrWhiteSpace(language) ? "kor" : language;
        }

        public string TesseractPath => _tesseractPath;

        public string Language => _language;

        public string Recognize(string imagePath, int pageSegmentationMode = DefaultPageSegmentationMode)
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

            var startInfo = new ProcessStartInfo
            {
                FileName = _tesseractPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                StandardErrorEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            };

            startInfo.ArgumentList.Add(fullImagePath);
            startInfo.ArgumentList.Add("stdout");
            startInfo.ArgumentList.Add("-l");
            startInfo.ArgumentList.Add(_language);
            startInfo.ArgumentList.Add("--psm");
            startInfo.ArgumentList.Add(pageSegmentationMode.ToString(CultureInfo.InvariantCulture));

            using var process = new Process { StartInfo = startInfo };
            var standardOutput = new StringBuilder();
            var standardError = new StringBuilder();

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    standardOutput.AppendLine(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    standardError.AppendLine(e.Data);
            };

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

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.WaitForExit();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                var error = standardError.ToString().Trim();
                throw new InvalidOperationException(
                    $"Tesseract terminó con código {process.ExitCode}." +
                    (string.IsNullOrEmpty(error) ? string.Empty : $" Detalle: {error}"));
            }

            return standardOutput.ToString();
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
                "No se encontró tesseract.exe. Instalalo, agregalo al PATH o pasá la ruta con --tesseract <ruta>.");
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
