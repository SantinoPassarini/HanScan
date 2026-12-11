using System.Drawing;
using System.Windows.Forms;

namespace HanScan.Gui.Controls
{
    /// <summary>
    /// Tarjeta de resultado: encabezado con chip, etiqueta y botón Copiar, más
    /// el texto seleccionable. La altura se calcula según el contenido, con un
    /// máximo de tres líneas visibles y scrollbar solo si hace falta.
    /// </summary>
    internal sealed class SectionCard : CardPanel
    {
        private readonly TextBox _textBox;
        private readonly Label _placeholder;
        private readonly Control _header;
        private readonly Color _textColor;

        public SectionCard(
            string title,
            string chipText,
            Color chipBackground,
            Color chipForeground,
            Font chipFont,
            Font textFont,
            Color textColor,
            string placeholder)
        {
            CornerRadius = 8;
            BorderColor = Theme.Border;
            BackColor = Theme.Card;
            Padding = new Padding(16, 12, 16, 12);
            _textColor = textColor;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Card,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = Theme.Card,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var chip = new LanguageChip(chipText, chipBackground, chipForeground, chipFont)
            {
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0),
            };

            var label = new Label
            {
                Text = title,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = Theme.SectionLabel,
                ForeColor = Theme.MutedText,
                Margin = new Padding(8, 0, 0, 0),
            };

            CopyButton = new RoundedButton
            {
                Text = "Copiar",
                Glyph = Glyphs.Copy,
                GlyphFont = Theme.Icon9,
                Variant = ButtonVariant.Ghost,
                Font = Theme.ButtonSmall,
                Size = new Size(92, 26),
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0),
                AccessibleName = $"Copiar {title.ToLowerInvariant()}",
            };

            header.Controls.Add(chip, 0, 0);
            header.Controls.Add(label, 1, 0);
            header.Controls.Add(CopyButton, 3, 0);
            _header = header;

            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Margin = new Padding(0, 4, 0, 0),
            };

            _textBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Card,
                ForeColor = textColor,
                Font = textFont,
                ScrollBars = ScrollBars.None,
                WordWrap = true,
                ShortcutsEnabled = true,
                TabStop = true,
                Margin = new Padding(0),
            };

            _placeholder = new Label
            {
                Text = placeholder,
                Dock = DockStyle.Fill,
                AutoSize = false,
                BackColor = Theme.Card,
                ForeColor = Theme.DisabledText,
                Font = Theme.BodySmall,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0),
            };

            body.Controls.Add(_textBox);
            body.Controls.Add(_placeholder);
            _placeholder.BringToFront();

            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(body, 0, 1);
            Controls.Add(layout);
        }

        public RoundedButton CopyButton { get; }

        public string Content => _textBox.Text;

        public void SetPlaceholder(string text) => _placeholder.Text = text;

        public void SetContent(string? text, bool muted = false, bool error = false)
        {
            _textBox.Text = text ?? string.Empty;
            _textBox.ForeColor = error
                ? Theme.Error
                : muted
                    ? Theme.MutedText
                    : _textColor;

            _placeholder.Visible = string.IsNullOrWhiteSpace(text);
            if (_placeholder.Visible)
                _placeholder.BringToFront();
        }

        /// <summary>
        /// Altura que necesita la tarjeta para mostrar hasta <paramref name="maxLines"/>
        /// líneas. Si el texto es más largo, activa el scrollbar interno.
        /// </summary>
        public int MeasureHeight(int width, int maxLines = 3)
        {
            var innerWidth = Math.Max(40, width - Padding.Horizontal - 2);
            var lineHeight = TextRenderer.MeasureText("가", _textBox.Font).Height;
            var text = string.IsNullOrEmpty(_textBox.Text) ? "가" : _textBox.Text;

            var measured = TextRenderer.MeasureText(
                text,
                _textBox.Font,
                new Size(innerWidth, int.MaxValue),
                TextFormatFlags.WordBreak |
                TextFormatFlags.TextBoxControl |
                TextFormatFlags.NoPadding).Height;

            var maxTextHeight = lineHeight * maxLines;
            var needsScroll = measured > maxTextHeight + 2;

            var scrollBars = needsScroll ? ScrollBars.Vertical : ScrollBars.None;
            if (_textBox.ScrollBars != scrollBars)
                _textBox.ScrollBars = scrollBars;

            var visibleHeight = Math.Min(measured, maxTextHeight);
            var gap = Dpi.Scale(this, 4);

            return Padding.Top + _header.Height + gap + visibleHeight + Padding.Bottom;
        }
    }
}
