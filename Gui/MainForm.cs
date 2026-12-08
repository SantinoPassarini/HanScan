using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using HanScan.Capture;
using HanScan.OCR;
using HanScan.Recognition;
using HanScan.Translation;

namespace HanScan.Gui
{
    /// <summary>
    /// Ventana principal: escucha el portapapeles, muestra la última captura
    /// (imagen + coreano + romanización + español) y guarda las últimas 20
    /// traducciones en un historial de solo lectura.
    /// </summary>
    internal sealed class MainForm : Form
    {
        private const int MaxHistoryEntries = 20;

        // Ventana para considerar que dos resultados idénticos son el mismo
        // aviso duplicado del portapapeles y no una captura nueva.
        private static readonly TimeSpan DuplicateHistoryWindow = TimeSpan.FromSeconds(3);

        private static readonly Color BackgroundColor = Color.FromArgb(243, 244, 246);
        private static readonly Color CardColor = Color.White;
        private static readonly Color HistoryCardColor = Color.FromArgb(250, 250, 251);
        private static readonly Color MutedTextColor = Color.FromArgb(110, 110, 110);
        private static readonly Color ListeningColor = Color.FromArgb(22, 135, 87);
        private static readonly Color PausedColor = Color.FromArgb(190, 120, 20);
        private static readonly Color ProcessingColor = Color.FromArgb(30, 90, 200);
        private static readonly Color ErrorColor = Color.FromArgb(180, 40, 40);
        private static readonly Color PrimaryButtonColor = Color.FromArgb(37, 99, 235);

        private readonly OcrService _ocr;
        private readonly AzureTranslator? _translator;
        private readonly int _pageSegmentationMode;
        private readonly string? _translationNote;

        private readonly ClipboardMonitor _monitor;
        private readonly SequentialOcrRunner _runner;
        private readonly List<HistoryEntry> _history = new();
        private readonly ConcurrentDictionary<string, long> _captureIds = new();
        private readonly ToolTip _toolTip = new();
        private readonly System.Windows.Forms.Timer _copyFeedbackTimer = new();

        private long _captureSequence;
        private long _latestCaptureId;
        private bool _listening = true;
        private bool _processing;
        private Image? _preview;
        private RecognitionResult? _currentResult;
        private Button? _copyFeedbackButton;

        private Label _statusLabel = null!;
        private Button _pauseButton = null!;
        private Button _clearPanelButton = null!;
        private Button _historyButton = null!;
        private Button _clearHistoryButton = null!;
        private Button _koreanCopyButton = null!;
        private Button _romanizationCopyButton = null!;
        private Button _spanishCopyButton = null!;
        private Panel _currentPanel = null!;
        private Panel _historyPanel = null!;
        private FlowLayoutPanel _historyFlow = null!;
        private PictureBox _previewBox = null!;
        private Label _emptyPreviewLabel = null!;
        private TextBox _koreanBox = null!;
        private TextBox _romanizationBox = null!;
        private TextBox _spanishBox = null!;

        // Se reutilizan al reconstruir el historial. Crear una fuente por
        // tarjeta y por captura terminaría filtrando handles GDI.
        private readonly Font _historyKoreanFont = new("Malgun Gothic", 10.5f, FontStyle.Bold);
        private readonly Font _historyRomanizationFont = new("Segoe UI", 9f, FontStyle.Italic);
        private readonly Font _historySpanishFont = new("Segoe UI", 9.5f);
        private readonly Font _historyTimeFont = new("Segoe UI", 8f);
        private readonly Font _emptyHistoryFont = new("Segoe UI", 9.5f);

        public MainForm(
            OcrService ocr,
            AzureTranslator? translator,
            int pageSegmentationMode,
            string? translationNote)
        {
            _ocr = ocr;
            _translator = translator;
            _pageSegmentationMode = pageSegmentationMode;
            _translationNote = translationNote;

            Text = "HanScan";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1040, 720);
            MinimumSize = new Size(860, 580);
            BackColor = BackgroundColor;
            Font = new Font("Segoe UI", 9f);

            BuildUi();
            UpdateStatus();
            UpdateCopyButtons();

            _copyFeedbackTimer.Interval = 1200;
            _copyFeedbackTimer.Tick += OnCopyFeedbackTick;

            _monitor = new ClipboardMonitor();
            _monitor.ClipboardImageAvailable += OnClipboardImageAvailable;
            _runner = new SequentialOcrRunner(
                ProcessImage,
                path =>
                {
                    _captureIds.TryRemove(path, out _);
                    ClipboardImageReader.TryDelete(path);
                });

            FormClosing += OnFormClosing;
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(0),
                BackColor = BackgroundColor,
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(BuildBody(), 0, 1);
            root.Controls.Add(BuildFooter(), 0, 2);
            Controls.Add(root);
        }

        private Control BuildHeader()
        {
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Padding = new Padding(20, 0, 20, 0),
                Margin = new Padding(0),
                BackColor = CardColor,
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var title = new Label
            {
                Text = "HanScan",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                ForeColor = Color.FromArgb(35, 35, 35),
                Margin = new Padding(0, 0, 14, 0),
            };

            _statusLabel = new Label
            {
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Margin = new Padding(0),
            };

            header.Controls.Add(title, 0, 0);
            header.Controls.Add(_statusLabel, 1, 0);
            return header;
        }

        private Control BuildBody()
        {
            var body = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(20, 16, 20, 16),
                BackColor = BackgroundColor,
            };

            _currentPanel = BuildCurrentPanel();
            _historyPanel = BuildHistoryPanel();
            _historyPanel.Visible = false;

            body.Controls.Add(_historyPanel);
            body.Controls.Add(_currentPanel);
            return body;
        }

        private Control BuildFooter()
        {
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(20, 0, 20, 0),
                Margin = new Padding(0),
                BackColor = CardColor,
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var hint = new Label
            {
                Text = string.IsNullOrWhiteSpace(_translationNote)
                    ? "Capturá con Win+Shift+S o copiá una imagen."
                    : _translationNote,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                ForeColor = MutedTextColor,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(0),
            };

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Anchor = AnchorStyles.Right,
                BackColor = CardColor,
                Margin = new Padding(0),
            };

            _pauseButton = MakeActionButton("Pausar");
            _pauseButton.Click += (_, _) => ToggleListening();

            _clearPanelButton = MakeActionButton("Limpiar panel");
            _clearPanelButton.Click += (_, _) => ClearCurrentPanel();

            _clearHistoryButton = MakeActionButton("Vaciar historial");
            _clearHistoryButton.Width = 130;
            _clearHistoryButton.Visible = false;
            _clearHistoryButton.Click += (_, _) => ClearHistory();

            _historyButton = MakeActionButton("Historial", primary: true);
            _historyButton.Click += (_, _) => ToggleHistory();

            actions.Controls.Add(_pauseButton);
            actions.Controls.Add(_clearPanelButton);
            actions.Controls.Add(_clearHistoryButton);
            actions.Controls.Add(_historyButton);

            footer.Controls.Add(hint, 0, 0);
            footer.Controls.Add(actions, 1, 0);
            return footer;
        }

        private Panel BuildCurrentPanel()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = CardColor,
                Padding = new Padding(16),
                BorderStyle = BorderStyle.FixedSingle,
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = CardColor,
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 20));

            var koreanSection = BuildTextSection(
                "COREANO",
                out _koreanBox,
                out _koreanCopyButton,
                new Font("Malgun Gothic", 12.5f),
                Color.Black);
            _koreanCopyButton.Click += (_, _) => CopyText(_currentResult?.Korean, _koreanCopyButton);
            _toolTip.SetToolTip(_koreanCopyButton, "Copiar el coreano");

            var romanizationSection = BuildTextSection(
                "ROMANIZACIÓN",
                out _romanizationBox,
                out _romanizationCopyButton,
                new Font("Segoe UI", 10.5f),
                Color.FromArgb(55, 55, 55));
            _romanizationCopyButton.Click += (_, _) =>
                CopyText(_currentResult?.Romanization, _romanizationCopyButton);
            _toolTip.SetToolTip(_romanizationCopyButton, "Copiar la romanización");

            var spanishSection = BuildTextSection(
                "ESPAÑOL",
                out _spanishBox,
                out _spanishCopyButton,
                new Font("Segoe UI", 10.5f),
                Color.FromArgb(55, 55, 55));
            _spanishCopyButton.Click += (_, _) => CopyText(_currentResult?.Spanish, _spanishCopyButton);
            _toolTip.SetToolTip(_spanishCopyButton, "Copiar el español");

            layout.Controls.Add(BuildPreviewArea(), 0, 0);
            layout.Controls.Add(koreanSection, 0, 1);
            layout.Controls.Add(romanizationSection, 0, 2);
            layout.Controls.Add(spanishSection, 0, 3);

            panel.Controls.Add(layout);
            return panel;
        }

        private Control BuildPreviewArea()
        {
            var container = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(249, 249, 250),
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 8),
            };

            _emptyPreviewLabel = new Label
            {
                Text = "Esperando una captura…",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = MutedTextColor,
                Font = new Font("Segoe UI", 10f),
            };

            _previewBox = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(249, 249, 250),
                Visible = false,
            };

            // El label queda detrás; el PictureBox lo tapa cuando hay imagen.
            container.Controls.Add(_emptyPreviewLabel);
            container.Controls.Add(_previewBox);
            return container;
        }

        private static Control BuildTextSection(
            string title,
            out TextBox box,
            out Button copyButton,
            Font font,
            Color foreColor)
        {
            var section = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = CardColor,
                Margin = new Padding(0, 0, 0, 2),
            };
            section.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            section.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = CardColor,
                Margin = new Padding(0),
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var titleLabel = new Label
            {
                Text = title,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = MutedTextColor,
                Margin = new Padding(0),
            };

            copyButton = MakeSectionButton("Copiar");

            header.Controls.Add(titleLabel, 0, 0);
            header.Controls.Add(copyButton, 1, 0);

            box = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = CardColor,
                ForeColor = foreColor,
                Font = font,
                ScrollBars = ScrollBars.Vertical,
                ShortcutsEnabled = true,
                TabStop = false,
                Margin = new Padding(0),
            };

            section.Controls.Add(header, 0, 0);
            section.Controls.Add(box, 0, 1);
            section.Controls.Add(
                new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(226, 227, 231) },
                0, 2);

            return section;
        }

        private Panel BuildHistoryPanel()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = CardColor,
                Padding = new Padding(16),
                BorderStyle = BorderStyle.FixedSingle,
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = CardColor,
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            layout.Controls.Add(new Label
            {
                Text = "HISTORIAL",
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = MutedTextColor,
                Margin = new Padding(0, 0, 0, 2),
            }, 0, 0);

            layout.Controls.Add(new Label
            {
                Text = $"Últimas {MaxHistoryEntries} traducciones",
                AutoSize = true,
                Font = new Font("Segoe UI", 9f),
                ForeColor = MutedTextColor,
                Margin = new Padding(0, 0, 0, 8),
            }, 0, 1);

            _historyFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = CardColor,
                Padding = new Padding(0, 4, 0, 4),
                Margin = new Padding(0),
            };
            _historyFlow.SizeChanged += (_, _) => ResizeHistoryCards();
            layout.Controls.Add(_historyFlow, 0, 2);

            panel.Controls.Add(layout);
            RebuildHistory();
            return panel;
        }

        private static Button MakeSectionButton(string text) => new()
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(66, 22),
            Padding = new Padding(8, 2, 8, 2),
            FlatStyle = FlatStyle.Flat,
            BackColor = CardColor,
            ForeColor = Color.FromArgb(70, 70, 70),
            Font = new Font("Segoe UI", 8f),
            Margin = new Padding(0),
            TabStop = false,
            FlatAppearance = { BorderColor = Color.FromArgb(215, 215, 219) },
        };

        private static Button MakeActionButton(string text, bool primary = false) => new()
        {
            Text = text,
            AutoSize = false,
            Width = 110,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? PrimaryButtonColor : Color.White,
            ForeColor = primary ? Color.White : Color.FromArgb(40, 40, 40),
            Margin = new Padding(8, 0, 0, 0),
            FlatAppearance =
            {
                BorderColor = primary ? PrimaryButtonColor : Color.FromArgb(210, 210, 214),
            },
        };

        private void ToggleListening()
        {
            _listening = !_listening;
            _pauseButton.Text = _listening ? "Pausar" : "Reanudar";
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (!_listening)
            {
                _statusLabel.Text = "● Pausado";
                _statusLabel.ForeColor = PausedColor;
            }
            else if (_processing)
            {
                _statusLabel.Text = "● Procesando…";
                _statusLabel.ForeColor = ProcessingColor;
            }
            else
            {
                _statusLabel.Text = "● Escuchando";
                _statusLabel.ForeColor = ListeningColor;
            }
        }

        private void OnClipboardImageAvailable()
        {
            if (!_listening)
                return;

            string? tempPath;
            try
            {
                tempPath = ClipboardImageReader.SaveCurrentImageToTempPng();
            }
            catch (Exception ex)
            {
                ShowError($"No se pudo leer el portapapeles: {ex.Message}");
                return;
            }

            if (tempPath is null)
                return;

            try
            {
                SetPreview(LoadPreview(tempPath));
            }
            catch (Exception ex)
            {
                ClipboardImageReader.TryDelete(tempPath);
                ShowError($"No se pudo mostrar la captura: {ex.Message}");
                return;
            }

            // El preview ya muestra la captura nueva: limpiamos el texto viejo
            // para no mezclar dos capturas distintas.
            _currentResult = null;
            _koreanBox.ForeColor = MutedTextColor;
            _koreanBox.Text = "Procesando…";
            _romanizationBox.Text = string.Empty;
            _spanishBox.Text = string.Empty;
            UpdateCopyButtons();

            var captureId = ++_captureSequence;
            _latestCaptureId = captureId;
            _captureIds[tempPath] = captureId;

            _processing = true;
            UpdateStatus();
            _runner.Enqueue(tempPath);
        }

        private void ProcessImage(string imagePath)
        {
            _captureIds.TryRemove(imagePath, out var captureId);

            PostToUi(() =>
            {
                _processing = true;
                UpdateStatus();
            });

            RecognitionResult result;
            try
            {
                var pipeline = new RecognitionPipeline(
                    _ocr,
                    _pageSegmentationMode,
                    raw: false,
                    _translator);
                result = pipeline.Recognize(imagePath);
            }
            catch (Exception ex)
            {
                result = RecognitionResult.Failure(ex.Message);
            }

            PostToUi(() =>
            {
                ApplyResult(captureId, result);
                _processing = false;
                UpdateStatus();
            });
        }

        private void ApplyResult(long captureId, RecognitionResult result)
        {
            // Si mientras tanto llegó otra captura, no pisamos el panel actual
            // con un resultado viejo. Igual queda en el historial.
            if (captureId == _latestCaptureId)
            {
                _currentResult = result.HasText ? result : null;

                if (!result.HasText)
                {
                    _koreanBox.ForeColor = ErrorColor;
                    _koreanBox.Text = result.Error ?? "No se detectó texto en la imagen.";
                    _romanizationBox.Text = string.Empty;
                    _spanishBox.Text = string.Empty;
                }
                else
                {
                    _koreanBox.ForeColor = Color.Black;
                    _koreanBox.Text = result.Korean;

                    _romanizationBox.Text = result.Romanization
                        ?? "No se pudo romanizar este texto.";

                    if (result.Spanish is not null)
                        _spanishBox.Text = result.Spanish;
                    else if (result.TranslationError is not null)
                        _spanishBox.Text = $"No se pudo traducir: {result.TranslationError}";
                    else if (_translator is null && !string.IsNullOrWhiteSpace(_translationNote))
                        _spanishBox.Text = _translationNote;
                    else
                        _spanishBox.Text = string.Empty;
                }

                UpdateCopyButtons();
            }

            if (result.HasText)
                AddHistoryEntry(result);
        }

        private void AddHistoryEntry(RecognitionResult result)
        {
            var now = DateTime.Now;

            // El portapapeles puede avisar más de una vez por la misma captura
            // (por ejemplo, si otra app lo reescribe en varios pasos). Esos
            // avisos generan resultados idénticos casi al mismo tiempo: nos
            // quedamos con el primero para no llenar el historial de repetidos.
            if (_history.Count > 0)
            {
                var last = _history[0];
                var isDuplicate =
                    now - last.Timestamp <= DuplicateHistoryWindow &&
                    string.Equals(last.Korean, result.Korean, StringComparison.Ordinal) &&
                    string.Equals(last.Spanish, result.Spanish, StringComparison.Ordinal);

                if (isDuplicate)
                    return;
            }

            _history.Insert(0, new HistoryEntry(now, result));
            if (_history.Count > MaxHistoryEntries)
                _history.RemoveAt(_history.Count - 1);

            RebuildHistory();
        }

        private void RebuildHistory()
        {
            while (_historyFlow.Controls.Count > 0)
            {
                var control = _historyFlow.Controls[0];
                _historyFlow.Controls.RemoveAt(0);
                control.Dispose();
            }

            if (_history.Count == 0)
            {
                _historyFlow.Controls.Add(new Label
                {
                    Text = "Todavía no hay traducciones.\nHacé una captura para empezar.",
                    AutoSize = false,
                    Width = HistoryCardWidth(),
                    Height = ScaleForDpi(80),
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = MutedTextColor,
                    Font = _emptyHistoryFont,
                    Margin = new Padding(0, ScaleForDpi(8), 0, 0),
                });
                return;
            }

            foreach (var entry in _history)
                _historyFlow.Controls.Add(CreateHistoryCard(entry));

            ResizeHistoryCards();
        }

        private Control CreateHistoryCard(HistoryEntry entry)
        {
            // Las tarjetas se crean después de abrir la ventana, así que no
            // pasan por el escalado automático de WinForms. Calculamos sus
            // alturas a partir del DPI actual para que el texto no se corte.
            var koreanRow = ScaleForDpi(48);
            var romanizationRow = ScaleForDpi(42);
            var spanishRow = ScaleForDpi(48);
            var timeRow = ScaleForDpi(20);
            var verticalPadding = ScaleForDpi(8);
            var horizontalPadding = ScaleForDpi(12);
            var cardHeight =
                koreanRow + romanizationRow + spanishRow + timeRow + verticalPadding * 2 + 2;

            var card = new Panel
            {
                BackColor = HistoryCardColor,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, ScaleForDpi(8)),
                Padding = new Padding(
                    horizontalPadding,
                    verticalPadding,
                    horizontalPadding,
                    verticalPadding),
                Height = cardHeight,
                Width = HistoryCardWidth(),
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Color.Transparent,
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, koreanRow));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, romanizationRow));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, spanishRow));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, timeRow));

            // Coreano, romanización y español son cuadros de texto de solo
            // lectura: se pueden seleccionar y copiar. La hora queda como
            // etiqueta, sin selección.
            var korean = MakeHistoryText(
                entry.Korean,
                _historyKoreanFont,
                Color.FromArgb(30, 30, 30));
            var romanization = MakeHistoryText(
                entry.Romanization ?? string.Empty,
                _historyRomanizationFont,
                Color.FromArgb(95, 95, 95));
            var spanish = MakeHistoryText(
                entry.Spanish ?? "Sin traducción",
                _historySpanishFont,
                Color.FromArgb(70, 70, 70));
            var time = MakeHistoryLabel(
                FormatTimestamp(entry.Timestamp),
                _historyTimeFont,
                MutedTextColor);

            layout.Controls.Add(korean, 0, 0);
            layout.Controls.Add(romanization, 0, 1);
            layout.Controls.Add(spanish, 0, 2);
            layout.Controls.Add(time, 0, 3);
            card.Controls.Add(layout);

            _toolTip.SetToolTip(korean, entry.Korean);
            _toolTip.SetToolTip(romanization, entry.Romanization);
            _toolTip.SetToolTip(spanish, entry.Spanish);

            return card;
        }

        private static TextBox MakeHistoryText(string text, Font font, Color color) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = HistoryCardColor,
            ForeColor = color,
            Font = font,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            ShortcutsEnabled = true,
            TabStop = false,
            Margin = new Padding(0),
        };

        private static Label MakeHistoryLabel(string text, Font font, Color color) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = font,
            ForeColor = color,
            Margin = new Padding(0),
        };

        private static string FormatTimestamp(DateTime timestamp) =>
            timestamp.Date == DateTime.Today
                ? $"Hoy · {timestamp:HH:mm}"
                : $"{timestamp:dd/MM/yyyy} · {timestamp:HH:mm}";

        /// <summary>
        /// Convierte una medida pensada a 96 DPI al DPI actual. Las tarjetas
        /// del historial se crean en ejecución y no pasan por el escalado
        /// automático que WinForms aplica al abrir la ventana.
        /// </summary>
        private int ScaleForDpi(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private int HistoryCardWidth()
        {
            var available = _historyFlow.ClientSize.Width
                - _historyFlow.Padding.Horizontal
                - SystemInformation.VerticalScrollBarWidth
                - ScaleForDpi(8);
            return Math.Max(220, available);
        }

        private void ResizeHistoryCards()
        {
            if (_historyFlow is null)
                return;

            var width = HistoryCardWidth();
            foreach (Control control in _historyFlow.Controls)
                control.Width = width;
        }

        private void ClearCurrentPanel()
        {
            _currentResult = null;
            SetPreview(null);
            _koreanBox.ForeColor = Color.Black;
            _koreanBox.Text = string.Empty;
            _romanizationBox.Text = string.Empty;
            _spanishBox.Text = string.Empty;
            UpdateCopyButtons();
        }

        private void ClearHistory()
        {
            if (_history.Count == 0)
                return;

            var confirm = MessageBox.Show(
                this,
                $"¿Vaciar las {_history.Count} traducciones del historial?",
                "HanScan",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
                return;

            _history.Clear();
            RebuildHistory();
        }

        private void ToggleHistory()
        {
            if (_historyPanel.Visible)
                ShowCurrent();
            else
                ShowHistory();
        }

        private void ShowHistory()
        {
            _historyPanel.Visible = true;
            _currentPanel.Visible = false;
            _historyPanel.BringToFront();
            _historyButton.Text = "Volver";
            _clearPanelButton.Visible = false;
            _clearHistoryButton.Visible = true;
            ResizeHistoryCards();
        }

        private void ShowCurrent()
        {
            _currentPanel.Visible = true;
            _historyPanel.Visible = false;
            _currentPanel.BringToFront();
            _historyButton.Text = "Historial";
            _clearPanelButton.Visible = true;
            _clearHistoryButton.Visible = false;
        }

        private void CopyText(string? text, Button button)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            try
            {
                Clipboard.SetText(text);

                if (_copyFeedbackButton is not null && _copyFeedbackButton != button)
                    _copyFeedbackButton.Text = "Copiar";

                _copyFeedbackButton = button;
                button.Text = "Copiado";
                _copyFeedbackTimer.Stop();
                _copyFeedbackTimer.Start();
            }
            catch (ExternalException)
            {
                ShowError("No se pudo copiar al portapapeles.");
            }
        }

        private void UpdateCopyButtons()
        {
            _koreanCopyButton.Enabled = _currentResult is not null;
            _romanizationCopyButton.Enabled = _currentResult?.Romanization is not null;
            _spanishCopyButton.Enabled = _currentResult?.Spanish is not null;
        }

        private void OnCopyFeedbackTick(object? sender, EventArgs e)
        {
            _copyFeedbackTimer.Stop();

            if (_copyFeedbackButton is not null)
                _copyFeedbackButton.Text = "Copiar";

            _copyFeedbackButton = null;
        }

        private void SetPreview(Image? image)
        {
            var previous = _preview;
            _preview = image;
            _previewBox.Image = image;
            _previewBox.Visible = image is not null;
            _emptyPreviewLabel.Visible = image is null;

            // Aseguramos que el control correcto quede arriba: la imagen tapa
            // el cartel de espera, y el cartel aparece cuando no hay imagen.
            if (image is null)
                _emptyPreviewLabel.BringToFront();
            else
                _previewBox.BringToFront();

            previous?.Dispose();
        }

        private static Image LoadPreview(string path)
        {
            using var stream = File.OpenRead(path);
            using var source = Image.FromStream(stream);
            return new Bitmap(source);
        }

        private void ShowError(string message)
        {
            _currentResult = null;
            ShowCurrent();
            _koreanBox.ForeColor = ErrorColor;
            _koreanBox.Text = message;
            _romanizationBox.Text = string.Empty;
            _spanishBox.Text = string.Empty;
            UpdateCopyButtons();
        }

        private void PostToUi(Action action)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
                return;

            try
            {
                if (InvokeRequired)
                    BeginInvoke(action);
                else
                    action();
            }
            catch (InvalidOperationException)
            {
                // La ventana se cerró (o perdió el handle) mientras el OCR
                // seguía corriendo. No hay nada que actualizar.
            }
        }

        private void OnFormClosing(object? sender, FormClosingEventArgs e)
        {
            _monitor.ClipboardImageAvailable -= OnClipboardImageAvailable;
            _monitor.Dispose();
            _runner.Dispose();
            SetPreview(null);
            _copyFeedbackTimer.Stop();
            _copyFeedbackTimer.Dispose();
            _toolTip.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                _historyKoreanFont.Dispose();
                _historyRomanizationFont.Dispose();
                _historySpanishFont.Dispose();
                _historyTimeFont.Dispose();
                _emptyHistoryFont.Dispose();
            }
        }
    }
}
