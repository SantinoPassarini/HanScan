using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HanScan.Gui.Controls
{
    /// <summary>
    /// Tecla estilizada del pie: fondo blanco, borde y esquinas suaves.
    /// </summary>
    internal sealed class KbdBadge : Control
    {
        public KbdBadge(string text)
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);

            Text = text;
            Font = Theme.Kbd;
            TabStop = false;

            var width = TextRenderer.MeasureText(text, Font).Width + Dpi.Scale(this, 12);
            Size = new Size(width, 20);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? Theme.Background);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using var path = CardPanel.CreatePath(bounds, Dpi.Scale(this, 4));
            using var brush = new SolidBrush(Theme.Card);
            graphics.FillPath(brush, path);

            using (var pen = new Pen(Theme.StrongBorder))
                graphics.DrawPath(pen, path);

            TextRenderer.DrawText(
                graphics,
                Text,
                Font,
                bounds,
                Color.FromArgb(55, 65, 81),
                TextFormatFlags.NoPadding |
                TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.HorizontalCenter);
        }
    }
}
