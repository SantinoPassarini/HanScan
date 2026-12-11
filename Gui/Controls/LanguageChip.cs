using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HanScan.Gui.Controls
{
    /// <summary>
    /// Chip pequeño que identifica el idioma de una tarjeta. Reemplaza a las
    /// banderas emoji, que en Windows no se dibujan.
    /// </summary>
    internal sealed class LanguageChip : Control
    {
        private readonly Color _background;
        private readonly Color _foreground;

        public LanguageChip(string text, Color background, Color foreground, Font font)
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);

            Text = text;
            _background = background;
            _foreground = foreground;
            Font = font;
            Size = new Size(22, 18);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? Theme.Card);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using var path = CardPanel.CreatePath(bounds, Dpi.Scale(this, 4));
            using var brush = new SolidBrush(_background);
            graphics.FillPath(brush, path);

            TextRenderer.DrawText(
                graphics,
                Text,
                Font,
                bounds,
                _foreground,
                TextFormatFlags.NoPadding |
                TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.HorizontalCenter);
        }
    }
}
