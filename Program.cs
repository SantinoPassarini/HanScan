using System.Text;
using System.Windows.Forms;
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
              dotnet run -- listen [opciones]

            El comando listen queda escuchando el portapapeles hasta Ctrl+C.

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
              dotnet run -- listen
              dotnet run -- listen --psm 7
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
                    "listen" => RunListen(args[1..]), // Escucha el portapapeles hasta Ctrl+C
                    _ => Error($"Comando desconocido: {args[0]}. Usá --help para ver las opciones."), // Algo distinto es un error
                };
            }
            catch (Exception ex) // Captura excepcion no esperada
            {
                return Error(ex.Message); // Muestra en rojo el mensaje de error y su código
            }
        }

        private static int RunOcr(string[] args)
        {
            var options = ParseOcrOptions(args, out var helpRequested);
            if (options is null)
                return 1;

            if (helpRequested)
            {
                Console.WriteLine(Usage);
                return 0;
            }

            if (options.ImagePath is null)
                return Error("Falta la ruta de la imagen. Usá: ocr <imagen>");

            return RecognizeImage(options.ImagePath, options);
        }

        /// <summary>
        /// Lee las opciones compartidas por los comandos ocr, clipboard y listen.
        /// Devuelve null si hubo un error (ya mostrado) y marca helpRequested si pidieron ayuda.
        /// </summary>
        private static OcrOptions? ParseOcrOptions(string[] args, out bool helpRequested)
        {
            helpRequested = false;
            var options = new OcrOptions();

            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--psm":
                        if (++i >= args.Length ||
                            !int.TryParse(args[i], out var pageSegmentationMode) ||
                            pageSegmentationMode is < 1 or > 13)
                        {
                            Error("--psm requiere un número entre 1 y 13.");
                            return null;
                        }

                        options.PageSegmentationMode = pageSegmentationMode;
                        break;

                    case "--lang": // Si se declara --lang yno encuentra el idioma, muestra error
                        if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]))
                        {
                            Error("--lang requiere un idioma, por ejemplo: kor");
                            return null;
                        }

                        options.Language = args[i];
                        break;

                    case "--tesseract": // Si se declara --tesseract y no encuentra la ruta, muestra error
                        if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]))
                        {
                            Error("--tesseract requiere una ruta.");
                            return null;
                        }

                        options.TesseractPath = args[i];
                        break;

                    case "--raw": // Si encuentra --raw, cambia el booleano
                        options.Raw = true;
                        break;

                    case "-h": // si encuentra ayuda, muestra la ayuda y termina con exito
                    case "--help":
                        helpRequested = true;
                        return options;

                    default: // Si encuentra un argumento que no es una bandera conocida
                        if (args[i].StartsWith('-'))
                        {
                            Error($"Opción desconocida: {args[i]}");
                            return null;
                        }

                        if (options.ImagePath is not null)
                        {
                            Error("Solo se puede procesar una imagen por vez.");
                            return null;
                        }

                        options.ImagePath = args[i];
                        break;
                }
            }

            return options;
        }

        /// <summary>
        /// Corre Tesseract sobre una imagen y muestra el resultado en consola.
        /// </summary>
        private static int RecognizeImage(string imagePath, OcrOptions options)
        {
            var ocr = new OcrService(options.TesseractPath, options.Language);
            return RecognizeImage(imagePath, ocr, options);
        }

        private static int RecognizeImage(string imagePath, OcrService ocr, OcrOptions options)
        {
            var text = ocr.Recognize(imagePath, options.PageSegmentationMode);
            var output = options.Raw ? text.Trim() : HangulTextNormalizer.Normalize(text);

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

        /// <summary>
        /// Queda escuchando los cambios del portapapeles hasta Ctrl+C.
        /// Cada imagen nueva se procesa con el mismo pipeline que ocr.
        /// </summary>
        private static int RunListen(string[] args)
        {
            var options = ParseOcrOptions(args, out var helpRequested);
            if (options is null)
                return 1;

            if (helpRequested)
            {
                Console.WriteLine(Usage);
                return 0;
            }

            if (options.ImagePath is not null)
            {
                return Error(
                    "El comando listen no acepta una imagen. " +
                    "Solo procesa lo que se copia al portapapeles.");
            }

            // Una sola instancia para reutilizarla en cada captura.
            // Si Tesseract no se encuentra, el constructor falla acá, antes de escuchar.
            var ocr = new OcrService(options.TesseractPath, options.Language);

            using var monitor = new ClipboardMonitor();
            using var runner = new SequentialOcrRunner(
                imagePath =>
                {
                    RecognizeImage(imagePath, ocr, options);
                    Console.WriteLine(); // Separa un resultado del siguiente
                },
                ClipboardImageReader.TryDelete);

            monitor.ClipboardImageAvailable += () => OnClipboardImageAvailable(runner);

            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true; // No matamos el proceso de golpe: salimos por el message loop
                monitor.RequestQuit();
            };

            Console.WriteLine("Escuchando el portapapeles. Hacé Win+Shift+S y el texto va a aparecer acá.");
            Console.WriteLine("Ctrl+C para salir.");
            Console.WriteLine();

            Application.Run(new ApplicationContext());
            return 0;
        }

        private static void OnClipboardImageAvailable(SequentialOcrRunner runner)
        {
            try
            {
                var tempPath = ClipboardImageReader.SaveCurrentImageToTempPng();
                if (tempPath is null)
                    return; // Había texto u otro formato: no es una captura.

                runner.Enqueue(tempPath);
            }
            catch (Exception ex)
            {
                // Un error de lectura no debe cortar la escucha.
                Console.Error.WriteLine($"Error: {ex.Message}");
            }
        }

        private static bool IsHelp(string arg) => arg is "-h" or "--help" or "help";

        private static int Error(string message)
        {
            Console.Error.WriteLine($"Error: {message}");
            return 1;
        }

        /// <summary>
        /// Opciones compartidas por los comandos de OCR.
        /// </summary>
        private sealed class OcrOptions
        {
            public string? ImagePath { get; set; }
            public int PageSegmentationMode { get; set; } = OcrService.DefaultPageSegmentationMode;
            public string Language { get; set; } = "kor";
            public string? TesseractPath { get; set; }
            public bool Raw { get; set; }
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
