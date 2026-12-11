using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using HanScan.Capture;
using HanScan.Gui;
using HanScan.OCR;
using HanScan.Recognition;
using HanScan.Translation;

namespace HanScan
{
    internal class Program
    {
        private const string Usage = """
            Uso:
              HanScan.exe                          Abre la ventana
              HanScan.exe ocr <imagen> [opciones]
              HanScan.exe clipboard [opciones]
              HanScan.exe listen [opciones]
              HanScan.exe gui [opciones]
              HanScan.exe translate <texto> [--check]
              HanScan.exe --version

            Sin argumentos abre la ventana y escucha el portapapeles.
            El comando listen queda escuchando el portapapeles hasta Ctrl+C.
            El comando gui abre la ventana y escucha el portapapeles.
            El comando translate traduce un texto sin pasar por OCR.
            La traducción usa el servicio de HanScan; no hace falta configurar
            ninguna clave.

            Opciones:
              --psm <1-13>        Fuerza un modo de segmentación de Tesseract
                                  (default: automático, prueba 3, 6, 7 y 8)
              --lang <idioma>     Idioma de Tesseract (default: kor)
              --tesseract <ruta>  Ruta a tesseract.exe
              --raw               Muestra el texto crudo, sin normalizar ni traducir
              --no-translate      Muestra solo coreano y romanización
              --check             Solo en translate: verifica el servicio de traducción
              -v, --version       Muestra la versión
              -h, --help          Muestra esta ayuda

            Ejemplos:
              HanScan.exe ocr "C:\ruta\imagen.jpg"
              HanScan.exe ocr "C:\ruta\imagen.jpg" --psm 6
              HanScan.exe ocr "C:\ruta\imagen.jpg" --psm 6 --raw
              HanScan.exe ocr "C:\ruta\imagen.jpg" --no-translate
              HanScan.exe clipboard
              HanScan.exe clipboard --psm 6 --raw
              HanScan.exe listen
              HanScan.exe listen --psm 7
              HanScan.exe gui
              HanScan.exe gui --psm 6
              HanScan.exe gui --no-translate
              HanScan.exe translate "나도 사랑해"
              HanScan.exe translate --check

            En desarrollo, anteponé "dotnet run --" a cualquier comando.
            """;

        private const string RomanizationLabel = "Romanización";
        private const string SpanishLabel = "Español";

        [STAThread] // El portapapeles de Windows requiere un hilo STA
        private static int Main(string[] args)
        {
            // Sin argumentos es una aplicación de escritorio: no hay consola
            // que enganchar. Con argumentos, WinExe se engancha a la consola
            // del proceso padre para que la CLI siga mostrando su salida.
            var isGui = args.Length == 0;

            if (!isGui)
            {
                AttachConsoleToParent();
                ConfigureConsoleEncoding(); // Prepara la consola para soportar hangul
                RedirectConsoleStreams();
            }

            try
            {
                if (isGui) // Sin argumentos abre la ventana
                    return RunGui(Array.Empty<string>());

                if (IsHelp(args[0])) // Si el primer argumento es ayuda
                {
                    Console.WriteLine(Usage); // Muestra la ayuda
                    return 0; // Código de éxito
                }

                if (IsVersion(args[0])) // --version no necesita consola gráfica
                {
                    Console.WriteLine($"HanScan {GetVersion()}");
                    return 0;
                }

                return args[0].ToLowerInvariant() switch // Procesa el primer argumento
                {
                    "ocr" => RunOcr(args[1..]), // Llama a RunOcr salteandose el primer argumento
                    "clipboard" => RunClipboard(args[1..]), // OCR sobre la imagen actual del portapapeles
                    "listen" => RunListen(args[1..]), // Escucha el portapapeles hasta Ctrl+C
                    "gui" => RunGui(args[1..]), // Ventana gráfica que escucha el portapapeles
                    "translate" => RunTranslate(args[1..]), // Traduce un texto suelto, sin OCR
                    _ => Error($"Comando desconocido: {args[0]}. Usá --help para ver las opciones."), // Algo distinto es un error
                };
            }
            catch (Exception ex) // Captura excepcion no esperada
            {
                // En modo ventana no hay consola: el error se muestra en un cuadro.
                return isGui ? ShowGuiError(ex) : Error(ex.Message);
            }
        }

        /// <summary>
        /// Se engancha a la consola del proceso que nos lanzó (cmd, PowerShell,
        /// terminal). Si no hay ninguna, crea una para no perder la salida.
        /// Es necesario porque el ejecutable es WinExe y no trae consola propia.
        /// </summary>
        private static void AttachConsoleToParent()
        {
            if (!AttachConsole(AttachParentProcess))
                AllocConsole();
        }

        /// <summary>
        /// Después de enganchar la consola, los streams estándar tienen que
        /// apuntar a sus handles nuevos para que <see cref="Console"/> escriba
        /// en la terminal del proceso padre.
        /// </summary>
        private static void RedirectConsoleStreams()
        {
            var stdout = Console.OpenStandardOutput();
            var stderr = Console.OpenStandardError();

            Console.SetOut(new StreamWriter(stdout) { AutoFlush = true });
            Console.SetError(new StreamWriter(stderr) { AutoFlush = true });
        }

        private static int ShowGuiError(Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "HanScan",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return 1;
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

            using var translator = CreateTranslator(options);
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
        private static int RecognizeImage(string imagePath, OcrOptions options, ProxyTranslator? translator)
        {
            var ocr = new OcrService(options.TesseractPath, options.Language);
            return RecognizeImage(imagePath, ocr, options, translator);
        }

        private static int RecognizeImage(
            string imagePath,
            OcrService ocr,
            OcrOptions options,
            ProxyTranslator? translator)
        {
            var pipeline = new RecognitionPipeline(
                ocr,
                options.PageSegmentationMode,
                options.Raw,
                translator);
            var result = pipeline.Recognize(imagePath);

            if (!result.HasText)
            {
                Console.Error.WriteLine(result.Error ?? "No se detectó texto en la imagen.");
                return 2;
            }

            Console.WriteLine(result.Korean);

            // --raw es diagnóstico puro: no romaniza ni traduce.
            if (options.Raw)
                return 0;

            if (result.Romanization is not null)
                Console.WriteLine($"{RomanizationLabel}: {result.Romanization}");
            else
                Console.Error.WriteLine("Aviso: no se pudo romanizar este texto.");

            if (result.Spanish is not null)
                Console.WriteLine($"{SpanishLabel}: {result.Spanish}");
            else if (result.TranslationError is not null)
                Console.Error.WriteLine($"No se pudo traducir: {result.TranslationError}");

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
        /// Crea el traductor si la traducción está activa y hay configuración.
        /// Si el servicio no está configurado, avisa una vez y se sigue sin traducir.
        /// </summary>
        private static ProxyTranslator? CreateTranslator(OcrOptions options)
        {
            var translator = TryCreateTranslator(options, out var warning);
            if (warning is not null)
                Console.Error.WriteLine($"Aviso: {warning} Se muestra solo coreano y romanización.");

            return translator;
        }

        /// <summary>
        /// Igual que <see cref="CreateTranslator"/> pero devuelve el motivo
        /// en vez de escribirlo en la consola. La GUI lo muestra en la ventana.
        /// </summary>
        private static ProxyTranslator? TryCreateTranslator(
            OcrOptions options,
            out string? warning)
        {
            warning = null;

            if (options.Raw || !options.Translate)
                return null;

            var settings = TranslationSettings.TryLoad(out var error);
            if (settings is null)
            {
                warning = error;
                return null;
            }

            return new ProxyTranslator(settings);
        }

        /// <summary>
        /// Abre la ventana de HanScan, que queda escuchando el portapapeles.
        /// La X cierra todo: no hay bandeja ni hotkey propia.
        /// </summary>
        private static int RunGui(string[] args)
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
                    "El comando gui no acepta una imagen. " +
                    "Las capturas se toman con Win+Shift+S y la ventana las detecta sola.");
            }

            if (options.Raw)
                return Error("--raw es solo para los comandos de consola; no aplica a gui.");

            var ocr = new OcrService(options.TesseractPath, options.Language);
            using var translator = TryCreateTranslator(options, out var translationWarning);

            string? translationNote = null;
            if (!options.Translate)
                translationNote = "Traducción desactivada (--no-translate).";
            else if (translator is null)
                translationNote = translationWarning
                    ?? "Traducción no disponible: el servicio no está configurado.";

            try
            {
                // Deben llamarse antes de crear la primera ventana.
                Application.SetHighDpiMode(HighDpiMode.SystemAware);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                Application.Run(new MainForm(
                    ocr,
                    translator,
                    options.PageSegmentationMode,
                    translationNote));
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ex.Message,
                    "HanScan",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
        }

        /// <summary>
        /// Traduce un texto coreano sin pasar por OCR. Sirve para probar la
        /// romanización y la conexión con el servicio de traducción en segundos.
        /// Con --check solo verifica que el servicio responda y traduzca.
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
                return Error(settingsError ?? "No se pudo cargar la configuración del servicio de traducción.");

            try
            {
                using var translator = new ProxyTranslator(settings);

                if (check)
                {
                    if (!translator.CheckAsync().GetAwaiter().GetResult())
                    {
                        return Error(
                            "El servicio de traducción está en línea pero no tiene la clave configurada.");
                    }

                    var sample = translator.TranslateAsync("안녕하세요").GetAwaiter().GetResult();
                    Console.WriteLine("El servicio de traducción respondió correctamente.");
                    Console.WriteLine($"안녕하세요 → {sample}");
                    return 0;
                }

                var korean = text.Normalize(NormalizationForm.FormC);
                var translation = translator.TranslateAsync(korean).GetAwaiter().GetResult();

                Console.WriteLine(korean);
                WriteRomanization(korean);
                Console.WriteLine($"{SpanishLabel}: {translation}");
                return 0;
            }
            catch (TranslationException ex)
            {
                Console.Error.WriteLine($"Error de traducción: {ex.Message}");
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
            using var translator = CreateTranslator(options);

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

        private static bool IsVersion(string arg) => arg is "-v" or "--version" or "version";

        /// <summary>
        /// Versión informativa del ensamblado, sin el sufijo de commit que
        /// algunos SDK agregan después de "+".
        /// </summary>
        private static string GetVersion()
        {
            var assembly = typeof(Program).Assembly;
            var informational = assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion;

            if (!string.IsNullOrWhiteSpace(informational))
            {
                var plus = informational.IndexOf('+');
                return plus >= 0 ? informational[..plus] : informational;
            }

            return assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        }

        private static int Error(string message)
        {
            Console.Error.WriteLine($"Error: {message}");
            return 1;
        }

        private const int AttachParentProcess = -1;

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachConsole(int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllocConsole();

        /// <summary>
        /// Opciones compartidas por los comandos de OCR.
        /// </summary>
        private sealed class OcrOptions
        {
            public string? ImagePath { get; set; }
            public int PageSegmentationMode { get; set; } = OcrService.AutoPageSegmentationMode;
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
