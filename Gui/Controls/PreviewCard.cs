using System.Drawing;
using System.Windows.Forms;

namespace HanScan.Gui.Controls
{
    /// <summary>
    /// Tarjeta superior con la última captura, su etiqueta y el botón para
    /// abrirla en grande. Cuando no hay imagen muestra un estado vacío.
    /// </summary>
    internal sealed class PreviewCard : CardPanel
    {
        private readonly PictureBox _picture;
        private readonly Panel _empty;
        private readonly Label _emptyTitle;
        private readonly Label _emptySubtitle;

        public PreviewCard()
        {
            CornerRadius = 8;
            BorderColor = Theme.Border;
            BackColor = Theme.Card;
            Padding = new Padding(16, 12, 16, 12);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Card,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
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

            var icon = new Label
            {
                Text = Glyphs.Picture,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = Theme.Icon9,
                ForeColor = Theme.MutedText,
                Margin = new Padding(0),
            };

            var label = new Label
            {
                Text = "Imagen del portapapeles",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Font = Theme.SectionLabel,
                ForeColor = Theme.MutedText,
                Margin = new Padding(7, 0, 0, 0),
            };

            ExpandButton = new RoundedButton
            {
                Glyph = Glyphs.Expand,
                GlyphFont = Theme.Icon9,
                Variant = ButtonVariant.Ghost,
                Size = new Size(28, 28),
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0),
                Enabled = false,
                AccessibleName = "Expandir imagen",
            };

            header.Controls.Add(icon, 0, 0);
            header.Controls.Add(label, 1, 0);
            header.Controls.Add(ExpandButton, 3, 0);

            var imageContainer = new CardPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Subtle,
                BorderColor = Theme.Border,
                CornerRadius = 6,
                Padding = new Padding(8),
                Margin = new Padding(0, 8, 0, 0),
            };

            _picture = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Theme.Subtle,
                Visible = false,
                Margin = new Padding(0),
            };

            _empty = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Subtle,
                Margin = new Padding(0),
            };

            var emptyLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Theme.Subtle,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            emptyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            emptyLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            emptyLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            emptyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

            _emptyTitle = new Label
            {
                Text = "Esperando una captura",
                AutoSize = false,
                Dock = DockStyle.Fill,
                Height = 24,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Theme.EmptyTitle,
                ForeColor = Theme.SecondaryText,
                BackColor = Theme.Subtle,
                Margin = new Padding(0),
            };

            _emptySubtitle = new Label
            {
                Text = "Capturá con Win + Shift + S o copiá una imagen.",
                AutoSize = false,
                Dock = DockStyle.Fill,
                Height = 22,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Theme.BodySmall,
                ForeColor = Theme.MutedText,
                BackColor = Theme.Subtle,
                Margin = new Padding(0),
            };

            emptyLayout.Controls.Add(_emptyTitle, 0, 1);
            emptyLayout.Controls.Add(_emptySubtitle, 0, 2);
            _empty.Controls.Add(emptyLayout);

            imageContainer.Controls.Add(_picture);
            imageContainer.Controls.Add(_empty);
            _empty.BringToFront();

            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(imageContainer, 0, 1);
            Controls.Add(layout);
        }

        public RoundedButton ExpandButton { get; }

        public void SetImage(
            Image? image,
            string emptyTitle = "Esperando una captura",
            string emptySubtitle = "Capturá con Win + Shift + S o copiá una imagen.")
        {
            _picture.Image = image;
            _picture.Visible = image is not null;
            _empty.Visible = image is null;
            ExpandButton.Enabled = image is not null;

            _emptyTitle.Text = emptyTitle;
            _emptySubtitle.Text = emptySubtitle;

            if (image is null)
                _empty.BringToFront();
            else
                _picture.BringToFront();
        }
    }
}
