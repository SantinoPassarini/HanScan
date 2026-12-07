using System.Text;
using HanScan.Capture;
using HanScan.OCR;

namespace HanScan
{
    internal class Program
    {
        private const string Usage = """
            Uso:
              dotnet run -- ocr <imagen> [opciones]
              dotnet run -- clipboard [opciones]

            Opciones:
              --psm <1-13>        Modo de segmentación de Tesseract (default: 3)
              --lang <idioma>     Idioma de Tesseract (default: kor)
              --tesseract <ruta>  Ruta a tesseract.exe
              --raw               Muestra el texto crudo, sin normalizar
              -h, --help          Muestra esta ayuda

            Ejemplos:
              dotnet run -- ocr "C:\ruta\imagen.jpg"
              dotnet run -- ocr "C:\ruta\imagen.jpg" --psm 6
              dotnet run -- ocr "C:\ruta\imagen.jpg" --psm 6 --raw
              dotnet run -- clipboard
              dotnet run -- clipboard --psm 6 --raw
            """;

        [STAThread] // El portapapeles de Windows requiere un hilo STA
        private static int Main(string[] args)
        {
            ConfigureConsoleEncoding(); // Prepara la consola para soportar hangul

            try
            {
                if (args.Length == 0) // Si no hay argumentos
                {
                    Console.WriteLine(Usage); // Muestra la ayuda
                    return 1; // Código de error
                }

                if (IsHelp(args[0])) // Si el primer argumento es ayuda
                {
                    Console.WriteLine(Usage); // Muestra la ayuda
                    return 0; // Código de éxito
                }

                return args[0].ToLowerInvariant() switch // Procesa el primer argumento
                {
                    "ocr" => RunOcr(args[1..]), // Llama a RunOcr salteandose el primer argumento
                    "clipboard" => RunClipboard(args[1..]), // OCR sobre la imagen actual del portapapeles
                    _ => Error($"Comando desconocido: {args[0]}. Usá --help para ver las opciones."), // Algo distinto a "ocr" es un error
                };
            }
            catch (Exception ex) // Captura excepcion no esperada
            {
                return Error(ex.Message); // Muestra en rojo el mensaje de error y su código
            }
        }

        private static int RunOcr(string[] args)
        {
            if (args.Length == 0)
                return Error("Falta la ruta de la imagen. Usá: ocr <imagen>");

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

                    case "--lang": // Si se declara --lang yno encuentra el idioma, muestra error
                        if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]))
                            return Error("--lang requiere un idioma, por ejemplo: kor");

                        language = args[i];
                        break;

                    case "--tesseract": // Si se declara --tesseract y no encuentra la ruta, muestra error
                        if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]))
                            return Error("--tesseract requiere una ruta.");

                        tesseractPath = args[i];
                        break;

                    case "--raw": // Si encuentra --raw, cambia el booleano
                        raw = true;
                        break;

                    case "-h": // si encuentra ayuda, muestra la ayuda y termina con exito
                    case "--help":
                        Console.WriteLine(Usage);
                        return 0;

                    default: // Si encuentra un argumento que no es una bandera conocida
                        if (args[i].StartsWith('-'))
                            return Error($"Opción desconocida: {args[i]}");

                        if (imagePath is not null)
                            return Error("Solo se puede procesar una imagen por vez.");

                        imagePath = args[i];
                        break;
                }
            }

            if (imagePath is null)
                return Error("Falta la ruta de la imagen. Usá: ocr <imagen>");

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

        /// <summary>
        /// Toma la imagen actual del portapapeles, la guarda como PNG temporal
        /// y reutiliza el comando ocr pasándole esa ruta como primer argumento.
        /// </summary>
        private static int RunClipboard(string[] args)
        {
            // Si pidieron ayuda, no hace falta tocar el portapapeles.
            foreach (var arg in args)
            {
                if (arg is "-h" or "--help")
                    return RunOcr(args);
            }

            var tempPath = ClipboardImageReader.SaveCurrentImageToTempPng();
            if (tempPath is null)
            {
                return Error(
                    "No hay ninguna imagen en el portapapeles. " +
                    "Copiá una captura con Win+Shift+S e intentá de nuevo.");
            }

            try
            {
                // La imagen temporal pasa a ser el primer argumento de "ocr".
                // El resto de las opciones (--psm, --raw, etc.) se conservan.
                var ocrArgs = new string[args.Length + 1];
                ocrArgs[0] = tempPath;
                Array.Copy(args, 0, ocrArgs, 1, args.Length);

                return RunOcr(ocrArgs);
            }
            finally
            {
                ClipboardImageReader.TryDelete(tempPath);
            }
        }

        private static bool IsHelp(string arg) => arg is "-h" or "--help" or "help";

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
