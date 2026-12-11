using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HanScan.Gui.Controls
{
    /// <summary>
    /// Logo pequeño: cuadrado oscuro redondeado con cuatro corchetes de
    /// escaneo. Se dibuja a mano para no depender de una imagen ni de una fuente
    /// de iconos.
    /// </summary>
    internal sealed class AppMark : Control
    {
        public AppMark()
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);

            Size = new Size(24, 24);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? Theme.Background);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using var path = CardPanel.CreatePath(bounds, Dpi.Scale(this, 6));
            using var background = new SolidBrush(Theme.DarkMark);
            graphics.FillPath(background, path);

            var inset = Dpi.Scale(this, 7);
            var arm = Dpi.Scale(this, 4);
            var penWidth = Math.Max(1.2f, Dpi.Scale(this, 2) * 0.85f);
            using var pen = new Pen(Color.White, penWidth)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };

            graphics.DrawLine(pen, inset, inset, inset + arm, inset);
            graphics.DrawLine(pen, inset, inset, inset, inset + arm);
            graphics.DrawLine(pen, Width - inset - 1, inset, Width - inset - arm - 1, inset);
            graphics.DrawLine(pen, Width - inset - 1, inset, Width - inset - 1, inset + arm);
            graphics.DrawLine(pen, inset, Height - inset - 1, inset + arm, Height - inset - 1);
            graphics.DrawLine(pen, inset, Height - inset - 1, inset, Height - inset - arm - 1);
            graphics.DrawLine(
                pen,
                Width - inset - 1,
                Height - inset - 1,
                Width - inset - arm - 1,
                Height - inset - 1);
            graphics.DrawLine(
                pen,
                Width - inset - 1,
                Height - inset - 1,
                Width - inset - 1,
                Height - inset - arm - 1);
        }
    }
}
