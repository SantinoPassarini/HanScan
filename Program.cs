using System.Text;
using HanScan.OCR;

namespace HanScan
{
    internal class Program
    {
        private const string Usage = """
            Uso:
              HanScan ocr <imagen> [opciones]

            Opciones:
              --psm <1-13>        Modo de segmentación de Tesseract (default: 3)
              --lang <idioma>     Idioma de Tesseract (default: kor)
              --tesseract <ruta>  Ruta a tesseract.exe
              --raw               Muestra el texto crudo, sin normalizar
              -h, --help          Muestra esta ayuda

            Ejemplos:
              HanScan ocr "C:\ruta\imagen.jpg"
              HanScan ocr "C:\ruta\imagen.jpg" --psm 6
              HanScan ocr "C:\ruta\imagen.jpg" --psm 6 --raw
            """;

        private static int Main(string[] args)
        {
            ConfigureConsoleEncoding();

            try
            {
                if (args.Length == 0)
                {
                    Console.WriteLine(Usage);
                    return 1;
                }

                if (IsHelp(args[0]))
                {
                    Console.WriteLine(Usage);
                    return 0;
                }

                return args[0].ToLowerInvariant() switch
                {
                    "ocr" => RunOcr(args[1..]),
                    _ => Error($"Comando desconocido: {args[0]}. Usá --help para ver las opciones."),
                };
            }
            catch (Exception ex)
            {
                return Error(ex.Message);
            }
        }

        private static int RunOcr(string[] args)
        {
            if (args.Length == 0)
                return Error("Falta la ruta de la imagen. Usá: HanScan ocr <imagen>");

            string? imagePath = null;
            var pageSegmentationMode = OcrService.DefaultPageSegmentationMode;
            var language = "kor";
            string? tesseractPath = null;
            var raw = false;

            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--psm":
                        if (++i >= args.Length ||
                            !int.TryParse(args[i], out pageSegmentationMode) ||
                            pageSegmentationMode is < 1 or > 13)
                        {
                            return Error("--psm requiere un número entre 1 y 13.");
                        }

                        break;

                    case "--lang":
                        if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]))
                            return Error("--lang requiere un idioma, por ejemplo: kor");

                        language = args[i];
                        break;

                    case "--tesseract":
                        if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]))
                            return Error("--tesseract requiere una ruta.");

                        tesseractPath = args[i];
                        break;

                    case "--raw":
                        raw = true;
                        break;

                    case "-h":
                    case "--help":
                        Console.WriteLine(Usage);
                        return 0;

                    default:
                        if (args[i].StartsWith('-'))
                            return Error($"Opción desconocida: {args[i]}");

                        if (imagePath is not null)
                            return Error("Solo se puede procesar una imagen por vez.");

                        imagePath = args[i];
                        break;
                }
            }

            if (imagePath is null)
                return Error("Falta la ruta de la imagen. Usá: HanScan ocr <imagen>");

            var ocr = new OcrService(tesseractPath, language);
            var text = ocr.Recognize(imagePath, pageSegmentationMode);
            var output = raw ? text.Trim() : HangulTextNormalizer.Normalize(text);

            if (string.IsNullOrWhiteSpace(output))
            {
                Console.Error.WriteLine("No se detectó texto en la imagen.");
                return 2;
            }

            Console.WriteLine(output);
            return 0;
        }

        private static bool IsHelp(string arg) =>
            arg is "-h" or "--help" or "help";

        private static int Error(string message)
        {
            Console.Error.WriteLine($"Error: {message}");
            return 1;
        }

        private static void ConfigureConsoleEncoding()
        {
            try
            {
                Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                Console.InputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            }
            catch (IOException)
            {
                // La consola puede no estar disponible si la salida está redirigida.
            }
        }
    }
}
