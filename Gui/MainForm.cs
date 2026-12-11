using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using HanScan.Capture;
using HanScan.Gui.Controls;
using HanScan.OCR;
using HanScan.Recognition;
using HanScan.Translation;

namespace HanScan.Gui
{
    /// <summary>
    /// Ventana principal: escucha el portapapeles, muestra la última captura
    /// (imagen + coreano + romanización + español) y guarda las últimas 20
    /// traducciones en un historial con acciones rápidas.
    /// </summary>
    internal sealed class MainForm : Form
    {
        private const int MaxHistoryEntries = 20;
        private const string DefaultEmptyTitle = "Esperando una captura";
        private const string DefaultEmptySubtitle =
            "Capturá con Win + Shift + S o copiá una imagen.";

        // Ventana para considerar que dos resultados idénticos son el mismo
        // aviso duplicado del portapapeles y no una captura nueva.
        private static readonly TimeSpan DuplicateHistoryWindow = TimeSpan.FromSeconds(3);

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
        private Action? _resetCopyFeedback;

        private StatusBadge _statusBadge = null!;
        private RoundedButton _pauseButton = null!;
        private RoundedButton _clearPanelButton = null!;
        private RoundedButton _historyButton = null!;
        private RoundedButton _clearHistoryButton = null!;
        private FlowLayoutPanel _resultsFlow = null!;
        private Control _currentPanel = null!;
        private Control _historyPanel = null!;
        private FlowLayoutPanel _historyFlow = null!;
        private Label? _emptyHistoryLabel;
        private PreviewCard _previewCard = null!;
        private SectionCard _koreanCard = null!;
        private SectionCard _romanizationCard = null!;
        private SectionCard _spanishCard = null!;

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

            Icon = AppIcon.Load();
            Text = "HanScan";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(980, 780);
            MinimumSize = new Size(840, 700);
            BackColor = Theme.Background;
            Font = Theme.Body;
            DoubleBuffered = true;

            BuildUi();
            UpdateStatus();
            UpdateCopyButtons();

            _copyFeedbackTimer.Interval = 1500;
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

            Shown += (_, _) =>
            {
                LayoutResultCards();
                ResizeHistoryCards();
            };

            FormClosing += OnFormClosing;
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(16),
                Margin = new Padding(0),
                BackColor = Theme.Background,
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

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
                ColumnCount = 4,
                RowCount = 1,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var mark = new AppMark
            {
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 0, 8, 0),
            };

            var title = new Label
            {
                Text = "HanScan",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = Theme.Title,
                ForeColor = Theme.PrimaryText,
                Margin = new Padding(0),
            };

            _statusBadge = new StatusBadge
            {
                Anchor = AnchorStyles.Left,
                Margin = new Padding(14, 0, 0, 0),
                AccessibleName = "Alternar pausa",
            };
            _statusBadge.Click += (_, _) => ToggleListening();
            _toolTip.SetToolTip(_statusBadge, "Pausar la escucha");

            header.Controls.Add(mark, 0, 0);
            header.Controls.Add(title, 1, 0);
            header.Controls.Add(_statusBadge, 2, 0);
            return header;
        }

        private Control BuildBody()
        {
            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Background,
                Margin = new Padding(0),
            };

            _currentPanel = BuildCurrentView();
            _historyPanel = BuildHistoryView();
            _historyPanel.Visible = false;

            body.Controls.Add(_historyPanel);
            body.Controls.Add(_currentPanel);

            return body;
        }

        private Control BuildCurrentView()
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 35));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 65));

            _previewCard = new PreviewCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 10),
            };
            _previewCard.ExpandButton.Click += (_, _) => ShowPreviewDialog();

            _koreanCard = new SectionCard(
                "COREANO",
                "한",
                Color.FromArgb(239, 246, 255),
                Theme.Accent,
                Theme.ChipKorean,
                Theme.KoreanMain,
                Theme.PrimaryText,
                "Sin texto todavía");

            _romanizationCard = new SectionCard(
                "ROMANIZACIÓN",
                "Aa",
                Theme.Background,
                Theme.SecondaryText,
                Theme.Chip,
                Theme.RomanizationMain,
                Theme.SecondaryText,
                "—");

            _spanishCard = new SectionCard(
                "ESPAÑOL",
                "ES",
                Color.FromArgb(245, 243, 255),
                Color.FromArgb(109, 40, 217),
                Theme.Chip,
                Theme.SpanishMain,
                Color.FromArgb(31, 41, 55),
                "—");

            _koreanCard.Margin = new Padding(0, 0, 0, 10);
            _romanizationCard.Margin = new Padding(0, 0, 0, 10);
            _spanishCard.Margin = new Padding(0);

            _koreanCard.CopyButton.Click += (_, _) =>
                CopyText(_currentResult?.Korean, _koreanCard.CopyButton);
            _romanizationCard.CopyButton.Click += (_, _) =>
                CopyText(_currentResult?.Romanization, _romanizationCard.CopyButton);
            _spanishCard.CopyButton.Click += (_, _) =>
                CopyText(_currentResult?.Spanish, _spanishCard.CopyButton);

            _toolTip.SetToolTip(_koreanCard.CopyButton, "Copiar el coreano");
            _toolTip.SetToolTip(_romanizationCard.CopyButton, "Copiar la romanización");
            _toolTip.SetToolTip(_spanishCard.CopyButton, "Copiar el español");

            _resultsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = false,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            _resultsFlow.Controls.Add(_koreanCard);
            _resultsFlow.Controls.Add(_romanizationCard);
            _resultsFlow.Controls.Add(_spanishCard);
            _resultsFlow.SizeChanged += (_, _) => LayoutResultCards();

            panel.Controls.Add(_previewCard, 0, 0);
            panel.Controls.Add(_resultsFlow, 0, 1);
            return panel;
        }

        private Control BuildHistoryView()
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var title = new Label
            {
                Text = "HISTORIAL",
                AutoSize = true,
                Font = Theme.HistoryTitle,
                ForeColor = Theme.PrimaryText,
                Margin = new Padding(0),
            };

            var subtitle = new Label
            {
                Text = $"Últimas {MaxHistoryEntries} traducciones",
                AutoSize = true,
                Font = Theme.BodySmall,
                ForeColor = Theme.MutedText,
                Margin = new Padding(0, 2, 0, 8),
            };

            header.Controls.Add(title, 0, 0);
            header.Controls.Add(subtitle, 0, 1);

            _historyFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            _historyFlow.SizeChanged += (_, _) => ResizeHistoryCards();

            panel.Controls.Add(header, 0, 0);
            panel.Controls.Add(_historyFlow, 0, 1);

            RebuildHistory();
            return panel;
        }

        private Control BuildFooter()
        {
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var hint = BuildHint();

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Anchor = AnchorStyles.Right,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };

            _pauseButton = MakeFooterButton("Pausar", Glyphs.Pause, ButtonVariant.Primary, 112);
            _pauseButton.Click += (_, _) => ToggleListening();

            _clearPanelButton = MakeFooterButton(
                "Limpiar panel",
                Glyphs.Delete,
                ButtonVariant.Secondary,
                136);
            _clearPanelButton.Click += (_, _) => ClearCurrentPanel();

            _clearHistoryButton = MakeFooterButton(
                "Vaciar historial",
                Glyphs.Delete,
                ButtonVariant.Danger,
                148);
            _clearHistoryButton.Visible = false;
            _clearHistoryButton.Click += (_, _) => ClearHistory();

            _historyButton = MakeFooterButton(
                "Historial",
                Glyphs.History,
                ButtonVariant.Secondary,
                112);
            _historyButton.Click += (_, _) => ToggleHistory();

            actions.Controls.Add(_pauseButton);
            actions.Controls.Add(_clearPanelButton);
            actions.Controls.Add(_clearHistoryButton);
            actions.Controls.Add(_historyButton);

            footer.Controls.Add(hint, 0, 0);
            footer.Controls.Add(actions, 1, 0);
            return footer;
        }

        private static Control BuildHint()
        {
            var hint = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Theme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };

            hint.Controls.Add(new Label
            {
                Text = Glyphs.Keyboard,
                AutoSize = true,
                Font = Theme.Icon9,
                ForeColor = Theme.MutedText,
                Margin = new Padding(0, 11, 6, 0),
            });

            hint.Controls.Add(MakeHintLabel("Capturá con", new Padding(0, 11, 4, 0)));
            hint.Controls.Add(new KbdBadge("Win") { Margin = new Padding(0, 9, 4, 0) });
            hint.Controls.Add(MakeHintLabel("+", new Padding(0, 11, 4, 0)));
            hint.Controls.Add(new KbdBadge("Shift") { Margin = new Padding(0, 9, 4, 0) });
            hint.Controls.Add(MakeHintLabel("+", new Padding(0, 11, 4, 0)));
            hint.Controls.Add(new KbdBadge("S") { Margin = new Padding(0, 9, 8, 0) });
            hint.Controls.Add(MakeHintLabel("o copiá una imagen", new Padding(0, 11, 0, 0)));

            return hint;
        }

        private static Label MakeHintLabel(string text, Padding margin) => new()
        {
            Text = text,
            AutoSize = true,
            Font = Theme.BodySmall,
            ForeColor = Theme.MutedText,
            Margin = margin,
        };

        private static RoundedButton MakeFooterButton(
            string text,
            string glyph,
            ButtonVariant variant,
            int width) => new()
        {
            Text = text,
            Glyph = glyph,
            GlyphFont = Theme.Icon9,
            Variant = variant,
            Font = Theme.Button,
            Size = new Size(width, 34),
            Margin = new Padding(8, 3, 0, 3),
            AccessibleName = text,
        };

        private void ToggleListening()
        {
            _listening = !_listening;
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (!_listening)
            {
                _statusBadge.SetState(StatusKind.Paused, "Pausado");
                _pauseButton.Text = "Reanudar";
                _pauseButton.Glyph = Glyphs.Play;
            }
            else if (_processing)
            {
                _statusBadge.SetState(StatusKind.Processing, "Procesando…");
                _pauseButton.Text = "Pausar";
                _pauseButton.Glyph = Glyphs.Pause;
            }
            else
            {
                _statusBadge.SetState(StatusKind.Listening, "Escuchando");
                _pauseButton.Text = "Pausar";
                _pauseButton.Glyph = Glyphs.Pause;
            }

            _pauseButton.Variant = _historyPanel.Visible
                ? ButtonVariant.Secondary
                : ButtonVariant.Primary;
            _pauseButton.AccessibleName = _pauseButton.Text;
            _toolTip.SetToolTip(
                _statusBadge,
                _listening ? "Pausar la escucha" : "Reanudar la escucha");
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
            _koreanCard.SetContent("Procesando…", muted: true);
            _romanizationCard.SetContent(null);
            _spanishCard.SetContent(null);
            UpdateCopyButtons();
            LayoutResultCards();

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

            // Creamos la miniatura antes de que el runner borre el temporal.
            var thumbnail = CreateThumbnailJpeg(imagePath);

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
                ApplyResult(captureId, result, thumbnail);
                _processing = false;
                UpdateStatus();
            });
        }

        private void ApplyResult(long captureId, RecognitionResult result, byte[]? thumbnail)
        {
            // Si mientras tanto llegó otra captura, no pisamos el panel actual
            // con un resultado viejo. Igual queda en el historial.
            if (captureId == _latestCaptureId)
            {
                _currentResult = result.HasText ? result : null;
                DisplayResult(result);
                UpdateCopyButtons();
                LayoutResultCards();
            }

            if (result.HasText)
                AddHistoryEntry(result, thumbnail);
        }

        private void DisplayResult(RecognitionResult result)
        {
            if (!result.HasText)
            {
                _koreanCard.SetContent(
                    result.Error ?? "No se detectó texto en la imagen.",
                    error: true);
                _romanizationCard.SetContent(null);
                _spanishCard.SetContent(null);
                return;
            }

            _koreanCard.SetContent(result.Korean);

            _romanizationCard.SetContent(
                result.Romanization ?? "No se pudo romanizar este texto.",
                muted: result.Romanization is null);

            if (result.Spanish is not null)
            {
                _spanishCard.SetContent(result.Spanish);
            }
            else if (result.TranslationError is not null)
            {
                _spanishCard.SetContent(
                    $"No se pudo traducir: {result.TranslationError}",
                    error: true);
            }
            else if (_translator is null && !string.IsNullOrWhiteSpace(_translationNote))
            {
                _spanishCard.SetContent(_translationNote, muted: true);
            }
            else
            {
                _spanishCard.SetContent(null);
            }
        }

        private void AddHistoryEntry(RecognitionResult result, byte[]? thumbnail)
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

            _history.Insert(0, new HistoryEntry(now, result, thumbnail));
            if (_history.Count > MaxHistoryEntries)
                _history.RemoveAt(_history.Count - 1);

            RebuildHistory();
        }

        private void RebuildHistory()
        {
            ResetCopyFeedback();

            _historyFlow.SuspendLayout();
            while (_historyFlow.Controls.Count > 0)
            {
                var control = _historyFlow.Controls[0];
                _historyFlow.Controls.RemoveAt(0);
                control.Dispose();
            }

            _emptyHistoryLabel = null;

            if (_history.Count == 0)
            {
                _emptyHistoryLabel = new Label
                {
                    Text = "Todavía no hay traducciones.\nHacé una captura para empezar.",
                    AutoSize = false,
                    Width = HistoryCardWidth(),
                    Height = ScaleForDpi(110),
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = Theme.MutedText,
                    BackColor = Theme.Background,
                    Font = Theme.BodySmall,
                    Margin = new Padding(0, ScaleForDpi(8), 0, 0),
                };
                _historyFlow.Controls.Add(_emptyHistoryLabel);
                _historyFlow.ResumeLayout();
                return;
            }

            foreach (var entry in _history)
            {
                var card = new HistoryCard(entry, DeviceDpi, _toolTip);
                card.CopyButton.Click += (_, _) =>
                    CopyText(entry.Spanish, card.CopyButton);
                card.RestoreButton.Click += (_, _) => RestoreEntry(entry);
                card.SetWidth(HistoryCardWidth());
                _historyFlow.Controls.Add(card);
            }

            _historyFlow.ResumeLayout();
            ResizeHistoryCards();
        }

        private void ResizeHistoryCards()
        {
            if (_historyFlow is null)
                return;

            var width = HistoryCardWidth();
            _historyFlow.SuspendLayout();

            foreach (Control control in _historyFlow.Controls)
            {
                if (control is HistoryCard card)
                {
                    card.SetWidth(width);
                }
                else
                {
                    control.Width = width;
                    control.Height = ScaleForDpi(110);
                }
            }

            _historyFlow.ResumeLayout();
        }

        private int HistoryCardWidth()
        {
            var available = _historyFlow.ClientSize.Width
                - _historyFlow.Padding.Horizontal
                - SystemInformation.VerticalScrollBarWidth
                - ScaleForDpi(2);

            return Math.Max(ScaleForDpi(240), available);
        }

        private void LayoutResultCards()
        {
            if (_resultsFlow is null || _resultsFlow.ClientSize.Width <= 0)
                return;

            var width = Math.Max(
                ScaleForDpi(240),
                _resultsFlow.ClientSize.Width - 1);

            _resultsFlow.SuspendLayout();
            foreach (var card in new[] { _koreanCard, _romanizationCard, _spanishCard })
            {
                card.Width = width;
                card.Height = card.MeasureHeight(width);
            }
            _resultsFlow.ResumeLayout();
        }

        private void ClearCurrentPanel()
        {
            ResetCopyFeedback();
            _currentResult = null;
            SetPreview(null);
            _koreanCard.SetContent(null);
            _romanizationCard.SetContent(null);
            _spanishCard.SetContent(null);
            UpdateCopyButtons();
            LayoutResultCards();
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

            ResetCopyFeedback();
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

            _clearPanelButton.Visible = false;
            _clearHistoryButton.Visible = true;

            _historyButton.Text = "Volver";
            _historyButton.Glyph = Glyphs.Back;
            _historyButton.Variant = ButtonVariant.Primary;
            _historyButton.Width = ScaleForDpi(104);
            _historyButton.AccessibleName = "Volver";

            UpdateStatus();
            ResizeHistoryCards();
        }

        private void ShowCurrent()
        {
            _currentPanel.Visible = true;
            _historyPanel.Visible = false;
            _currentPanel.BringToFront();

            _clearPanelButton.Visible = true;
            _clearHistoryButton.Visible = false;

            _historyButton.Text = "Historial";
            _historyButton.Glyph = Glyphs.History;
            _historyButton.Variant = ButtonVariant.Secondary;
            _historyButton.Width = ScaleForDpi(112);
            _historyButton.AccessibleName = "Historial";

            UpdateStatus();
            LayoutResultCards();
        }

        private void RestoreEntry(HistoryEntry entry)
        {
            _currentResult = new RecognitionResult
            {
                Korean = entry.Korean,
                Romanization = entry.Romanization,
                Spanish = entry.Spanish,
            };

            DisplayResult(_currentResult);
            ShowCurrent();

            if (entry.ThumbnailJpeg is { Length: > 0 })
            {
                try
                {
                    using var stream = new MemoryStream(entry.ThumbnailJpeg);
                    using var image = Image.FromStream(stream);
                    SetPreview(new Bitmap(image));
                }
                catch
                {
                    SetPreview(
                        null,
                        "Sin imagen guardada",
                        "No se pudo recuperar la captura de esta entrada.");
                }
            }
            else
            {
                SetPreview(
                    null,
                    "Sin imagen guardada",
                    "Esta entrada del historial no conserva la captura.");
            }

            UpdateCopyButtons();
            LayoutResultCards();
        }

        private void CopyText(string? text, RoundedButton button)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            try
            {
                Clipboard.SetText(text);
            }
            catch (ExternalException)
            {
                ShowError("No se pudo copiar al portapapeles.");
                return;
            }

            ResetCopyFeedback();

            var previousGlyph = button.Glyph;
            var previousText = button.Text;
            var previousVariant = button.Variant;

            _resetCopyFeedback = () =>
            {
                if (button.IsDisposed)
                    return;

                button.Glyph = previousGlyph;
                button.Text = previousText;
                button.Variant = previousVariant;
            };

            button.Glyph = Glyphs.Check;
            if (!string.IsNullOrEmpty(previousText))
                button.Text = "Copiado";
            button.Variant = ButtonVariant.Success;

            _copyFeedbackTimer.Stop();
            _copyFeedbackTimer.Start();
        }

        private void ResetCopyFeedback()
        {
            _copyFeedbackTimer.Stop();
            var reset = _resetCopyFeedback;
            _resetCopyFeedback = null;

            try
            {
                reset?.Invoke();
            }
            catch (ObjectDisposedException)
            {
                // La tarjeta se reconstruyó mientras el aviso estaba activo.
            }
        }

        private void UpdateCopyButtons()
        {
            _koreanCard.CopyButton.Enabled =
                !string.IsNullOrWhiteSpace(_currentResult?.Korean);
            _romanizationCard.CopyButton.Enabled =
                !string.IsNullOrWhiteSpace(_currentResult?.Romanization);
            _spanishCard.CopyButton.Enabled =
                !string.IsNullOrWhiteSpace(_currentResult?.Spanish);
        }

        private void OnCopyFeedbackTick(object? sender, EventArgs e)
        {
            ResetCopyFeedback();
        }

        private void SetPreview(
            Image? image,
            string emptyTitle = DefaultEmptyTitle,
            string emptySubtitle = DefaultEmptySubtitle)
        {
            var previous = _preview;
            _preview = image;
            _previewCard.SetImage(image, emptyTitle, emptySubtitle);
            previous?.Dispose();
        }

        private void ShowPreviewDialog()
        {
            if (_preview is null)
                return;

            using var copy = new Bitmap(_preview);
            using var dialog = new PreviewDialog(copy);
            dialog.ShowDialog(this);
        }

        private static Image LoadPreview(string path)
        {
            using var stream = File.OpenRead(path);
            using var source = Image.FromStream(stream);
            return new Bitmap(source);
        }

        private static byte[]? CreateThumbnailJpeg(string imagePath)
        {
            try
            {
                using var stream = File.OpenRead(imagePath);
                using var source = Image.FromStream(stream);

                const int maxSide = 480;
                var scale = Math.Min(
                    1.0,
                    Math.Min(maxSide / (double)source.Width, maxSide / (double)source.Height));
                var width = Math.Max(1, (int)Math.Round(source.Width * scale));
                var height = Math.Max(1, (int)Math.Round(source.Height * scale));

                using var thumbnail = new Bitmap(width, height);
                using (var graphics = Graphics.FromImage(thumbnail))
                {
                    graphics.InterpolationMode =
                        System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode =
                        System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    graphics.DrawImage(source, 0, 0, width, height);
                }

                using var output = new MemoryStream();
                thumbnail.Save(output, ImageFormat.Jpeg);
                return output.ToArray();
            }
            catch
            {
                // Si no se puede generar la miniatura, la entrada sigue siendo
                // útil: solo no podrá restaurar la imagen.
                return null;
            }
        }

        private void ShowError(string message)
        {
            ResetCopyFeedback();
            _currentResult = null;
            ShowCurrent();
            _koreanCard.SetContent(message, error: true);
            _romanizationCard.SetContent(null);
            _spanishCard.SetContent(null);
            UpdateCopyButtons();
            LayoutResultCards();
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

        private int ScaleForDpi(int value) => Dpi.Scale(this, value);

        private void OnFormClosing(object? sender, FormClosingEventArgs e)
        {
            ResetCopyFeedback();
            _monitor.ClipboardImageAvailable -= OnClipboardImageAvailable;
            _monitor.Dispose();
            _runner.Dispose();
            SetPreview(null);
            _copyFeedbackTimer.Stop();
            _copyFeedbackTimer.Dispose();
            _toolTip.Dispose();
        }
    }
}
