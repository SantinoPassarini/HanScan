using System.Drawing;
using System.Windows.Forms;

namespace HanScan.Gui.Controls
{
    /// <summary>
    /// Tarjeta del historial: textos seleccionables, acciones rápidas y
    /// timestamp. La altura se calcula según el contenido, dentro del único
    /// scroll de la lista.
    /// </summary>
    internal sealed class HistoryCard : CardPanel
    {
        private readonly int _dpi;
        private readonly TextBox _korean;
        private readonly TextBox _romanization;
        private readonly TextBox _spanish;
        private readonly Label _time;
        private readonly TableLayoutPanel _content;
        private readonly FlowLayoutPanel _actions;

        public HistoryCard(HistoryEntry entry, int dpi, ToolTip toolTip)
        {
            _dpi = dpi;
            CornerRadius = 8;
            BorderColor = Theme.Border;
            BackColor = Theme.Card;
            Padding = new Padding(S(16), S(12), S(16), S(12));

            _korean = MakeText(
                entry.Korean,
                Theme.KoreanHistory,
                Theme.PrimaryText);

            _romanization = MakeText(
                entry.Romanization ?? string.Empty,
                Theme.RomanizationHistory,
                Theme.MutedText);

            _spanish = MakeText(
                entry.Spanish ?? "Sin traducción",
                Theme.SpanishHistory,
                entry.Spanish is null ? Theme.DisabledText : Color.FromArgb(0x1F, 0x29, 0x37));

            _time = new Label
            {
                Text = FormatTimestamp(entry.Timestamp),
                AutoSize = false,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Theme.Timestamp,
                ForeColor = Theme.MutedText,
                BackColor = Theme.Card,
                Margin = new Padding(0, S(8), 0, 0),
            };

            _content = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Theme.Card,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            _content.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));
            _content.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));
            _content.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));
            _content.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));

            _romanization.Margin = new Padding(0, S(2), 0, 0);
            _spanish.Margin = new Padding(0, S(6), 0, 0);

            _content.Controls.Add(_korean, 0, 0);
            _content.Controls.Add(_romanization, 0, 1);
            _content.Controls.Add(_spanish, 0, 2);
            _content.Controls.Add(_time, 0, 3);

            CopyButton = new RoundedButton
            {
                Text = "Copiar traducción",
                ShowText = false,
                Glyph = Glyphs.Copy,
                GlyphFont = Theme.Icon9,
                Variant = ButtonVariant.Ghost,
                Size = new Size(S(28), S(28)),
                Margin = new Padding(0, 0, S(6), 0),
                AccessibleName = "Copiar traducción",
            };

            RestoreButton = new RoundedButton
            {
                Text = "Mostrar en el panel principal",
                ShowText = false,
                Glyph = Glyphs.Restore,
                GlyphFont = Theme.Icon9,
                Variant = ButtonVariant.Ghost,
                Size = new Size(S(28), S(28)),
                Margin = new Padding(0),
                AccessibleName = "Mostrar en el panel principal",
            };

            toolTip.SetToolTip(CopyButton, "Copiar el español");
            toolTip.SetToolTip(RestoreButton, "Mostrar esta entrada en el panel");

            _actions = new FlowLayoutPanel
            {
                AutoSize = false,
                Size = new Size(S(62), S(28)),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.Card,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            _actions.Controls.Add(CopyButton);
            _actions.Controls.Add(RestoreButton);

            Controls.Add(_content);
            Controls.Add(_actions);

            CopyButton.Enabled = !string.IsNullOrWhiteSpace(entry.Spanish);
            SetWidth(S(420));
        }

        public RoundedButton CopyButton { get; }

        public RoundedButton RestoreButton { get; }

        public void SetWidth(int width)
        {
            SuspendLayout();

            Width = width;
            var actionsWidth = S(62);
            var contentWidth = Math.Max(
                S(140),
                width - Padding.Horizontal - actionsWidth - S(12));

            var koreanHeight = MeasureHeight(_korean.Text, _korean.Font, contentWidth);
            var romanizationHeight = MeasureHeight(
                _romanization.Text,
                _romanization.Font,
                contentWidth);
            var spanishHeight = MeasureHeight(_spanish.Text, _spanish.Font, contentWidth);
            var timeHeight = S(16);

            _korean.Visible = koreanHeight > 0;
            _romanization.Visible = romanizationHeight > 0;
            _spanish.Visible = spanishHeight > 0;

            var romanizationMargin = romanizationHeight > 0 ? S(2) : 0;
            var spanishMargin = spanishHeight > 0 ? S(6) : 0;
            var timeMargin = S(8);

            var contentHeight =
                koreanHeight +
                romanizationHeight + romanizationMargin +
                spanishHeight + spanishMargin +
                timeHeight + timeMargin;

            _content.SuspendLayout();
            _content.RowStyles.Clear();
            _content.RowStyles.Add(new RowStyle(SizeType.Absolute, koreanHeight));
            _content.RowStyles.Add(new RowStyle(
                SizeType.Absolute,
                romanizationHeight + romanizationMargin));
            _content.RowStyles.Add(new RowStyle(
                SizeType.Absolute,
                spanishHeight + spanishMargin));
            _content.RowStyles.Add(new RowStyle(
                SizeType.Absolute,
                timeHeight + timeMargin));
            _content.Location = new Point(Padding.Left, Padding.Top);
            _content.Size = new Size(contentWidth, contentHeight);
            _content.ResumeLayout();

            _actions.Location = new Point(
                Math.Max(Padding.Left, width - Padding.Right - actionsWidth),
                Padding.Top);

            Height = Math.Max(
                S(96),
                Padding.Top + Math.Max(contentHeight, _actions.Height) + Padding.Bottom);

            ResumeLayout();
        }

        private int MeasureHeight(string text, Font font, int width)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;

            var measured = TextRenderer.MeasureText(
                text,
                font,
                new Size(Math.Max(S(40), width), int.MaxValue),
                TextFormatFlags.WordBreak |
                TextFormatFlags.TextBoxControl |
                TextFormatFlags.NoPadding).Height;

            return measured + S(2);
        }

        private TextBox MakeText(string text, Font font, Color color) => new()
        {
            Text = text,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Card,
            ForeColor = color,
            Font = font,
            ScrollBars = ScrollBars.None,
            WordWrap = true,
            ShortcutsEnabled = true,
            TabStop = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
        };

        private int S(int value) => (int)Math.Round(value * _dpi / 96.0);

        private static string FormatTimestamp(DateTime timestamp) =>
            timestamp.Date == DateTime.Today
                ? $"Hoy · {timestamp:HH:mm}"
                : $"{timestamp:dd/MM/yyyy} · {timestamp:HH:mm}";
    }
}
