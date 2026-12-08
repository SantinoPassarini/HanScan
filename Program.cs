using System.Text;
using System.Windows.Forms;
using HanScan.Capture;
using HanScan.OCR;
using HanScan.Translation;

namespace HanScan
{
    internal class Program
    {
        private const string Usage = """
            Uso:
              dotnet run -- ocr <imagen> [opciones]
              dotnet run -- clipboard [opciones]
              dotnet run -- listen [opciones]
              dotnet run -- translate <texto> [--check]

            El comando listen queda escuchando el portapapeles hasta Ctrl+C.
            El comando translate traduce un texto sin pasar por OCR.
            La traducción usa Azure Translator; la configuración vive en
            %APPDATA%\HanScan\settings.json.

            Opciones:
              --psm <1-13>        Modo de segmentación de Tesseract (default: 3)
              --lang <idioma>     Idioma de Tesseract (default: kor)
              --tesseract <ruta>  Ruta a tesseract.exe
              --raw               Muestra el texto crudo, sin normalizar ni traducir
              --no-translate      Muestra solo coreano y romanización
              --check             Solo en translate: verifica la conexión con Azure
              -h, --help          Muestra esta ayuda

            Ejemplos:
              dotnet run -- ocr "C:\ruta\imagen.jpg"
              dotnet run -- ocr "C:\ruta\imagen.jpg" --psm 6
              dotnet run -- ocr "C:\ruta\imagen.jpg" --psm 6 --raw
              dotnet run -- ocr "C:\ruta\imagen.jpg" --no-translate
              dotnet run -- clipboard
              dotnet run -- clipboard --psm 6 --raw
              dotnet run -- listen
              dotnet run -- listen --psm 7
              dotnet run -- translate "나도 사랑해"
              dotnet run -- translate --check
            """;

        private const string RomanizationLabel = "Romanización";
        private const string SpanishLabel = "Español";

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
                    "translate" => RunTranslate(args[1..]), // Traduce un texto suelto, sin OCR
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

            using var translator = CreateAzureTranslator(options);
            return RecognizeImage(options.ImagePath, options, translator);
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

                    case "--no-translate": // Solo coreano y romanización
                        options.Translate = false;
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
        /// Corre Tesseract sobre una imagen y muestra coreano, romanización y traducción.
        /// </summary>
        private static int RecognizeImage(string imagePath, OcrOptions options, AzureTranslator? translator)
        {
            var ocr = new OcrService(options.TesseractPath, options.Language);
            return RecognizeImage(imagePath, ocr, options, translator);
        }

        private static int RecognizeImage(
            string imagePath,
            OcrService ocr,
            OcrOptions options,
            AzureTranslator? translator)
        {
            var result = ocr.Recognize(imagePath, options.PageSegmentationMode);
            var korean = options.Raw ? result.Text.Trim() : HangulTextNormalizer.Normalize(result);

            if (string.IsNullOrWhiteSpace(korean))
            {
                Console.Error.WriteLine("No se detectó texto en la imagen.");
                return 2;
            }

            // NFC recompone jamo separados (NFD) en sílabas reales. Sin esto,
            // ni la romanización ni la traducción reconocen el texto.
            if (!options.Raw)
                korean = korean.Normalize(NormalizationForm.FormC);

            Console.WriteLine(korean);

            // --raw es diagnóstico puro: no romaniza ni traduce.
            if (options.Raw)
                return 0;

            WriteRomanization(korean);

            // Con al menos una letra alcanza: Azure traduce hangul, jamo,
            // hanja o latín, y así no se manda solo ruido como ". 300".
            if (translator is null || !HasLetter(korean))
                return 0;

            try
            {
                var spanish = translator.TranslateAsync(korean).GetAwaiter().GetResult();
                Console.WriteLine($"{SpanishLabel}: {spanish}");
            }
            catch (AzureTranslationException ex)
            {
                // Si falla la traducción, el OCR y la romanización no se pierden.
                Console.Error.WriteLine($"No se pudo traducir: {ex.Message}");
            }

            return 0;
        }

        /// <summary>
        /// Imprime la romanización si la librería pudo calcularla. Si falla,
        /// avisa y deja que la traducción siga su curso.
        /// </summary>
        private static void WriteRomanization(string korean)
        {
            var romanization = Romanizer.ToLatin(korean);
            if (romanization is null)
            {
                Console.Error.WriteLine("Aviso: no se pudo romanizar este texto.");
                return;
            }

            Console.WriteLine($"{RomanizationLabel}: {romanization}");
        }

        /// <summary>
        /// Indica si el texto tiene al menos una letra de cualquier escritura.
        /// Sirve para no gastar cuota con basura pura del OCR (". 300", "#$%").
        /// </summary>
        private static bool HasLetter(string text)
        {
            foreach (var character in text)
            {
                if (char.IsLetter(character))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Crea el traductor de Azure si la traducción está activa y hay configuración.
        /// Si falta la key, avisa una vez y se sigue sin traducir.
        /// </summary>
        private static AzureTranslator? CreateAzureTranslator(OcrOptions options)
        {
            if (options.Raw || !options.Translate)
                return null;

            var settings = TranslationSettings.TryLoad(out var error);
            if (settings is null)
            {
                Console.Error.WriteLine($"Aviso: {error} Se muestra solo coreano y romanización.");
                return null;
            }

            return new AzureTranslator(settings);
        }

        /// <summary>
        /// Traduce un texto coreano sin pasar por OCR. Sirve para probar la
        /// romanización y la conexión con Azure en segundos.
        /// Con --check solo verifica que las credenciales funcionen.
        /// </summary>
        private static int RunTranslate(string[] args)
        {
            var check = false;
            var words = new List<string>();

            foreach (var arg in args)
            {
                switch (arg)
                {
                    case "--check":
                        check = true;
                        break;

                    case "-h":
                    case "--help":
                        Console.WriteLine(Usage);
                        return 0;

                    default:
                        if (arg.StartsWith('-'))
                            return Error($"Opción desconocida: {arg}");

                        words.Add(arg);
                        break;
                }
            }

            var text = string.Join(' ', words).Trim();
            if (!check && text.Length == 0)
                return Error("Falta el texto a traducir. Usá: translate \"나도 사랑해\"");

            var settings = TranslationSettings.TryLoad(out var settingsError);
            if (settings is null)
                return Error(settingsError ?? "No se pudo cargar la configuración de Azure.");

            var korean = (check ? "안녕하세요" : text).Normalize(NormalizationForm.FormC);

            try
            {
                using var translator = new AzureTranslator(settings);
                var translation = translator.TranslateAsync(korean).GetAwaiter().GetResult();

                if (check)
                {
                    Console.WriteLine("Azure respondió correctamente.");
                    Console.WriteLine($"{korean} → {translation}");
                    return 0;
                }

                Console.WriteLine(korean);
                WriteRomanization(korean);
                Console.WriteLine($"{SpanishLabel}: {translation}");
                return 0;
            }
            catch (AzureTranslationException ex)
            {
                Console.Error.WriteLine($"Error de Azure: {ex.Message}");
                return 3;
            }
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
            using var translator = CreateAzureTranslator(options);

            using var monitor = new ClipboardMonitor();
            using var runner = new SequentialOcrRunner(
                imagePath =>
                {
                    RecognizeImage(imagePath, ocr, options, translator);
                    Console.WriteLine(); // Separa un resultado del siguiente
                },
                ClipboardImageReader.TryDelete);

            monitor.ClipboardImageAvailable += () => OnClipboardImageAvailable(runner);

            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true; // No matamos el proceso de golpe: salimos por el message loop
                monitor.RequestQuit();
            };

            Console.WriteLine("Escuchando el portapapeles. Hacé Win+Shift+S y el resultado va a aparecer acá.");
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
            public bool Translate { get; set; } = true;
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
