using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HanScan.Gui.Controls
{
    internal enum StatusKind
    {
        Listening,
        Paused,
        Processing,
    }

    /// <summary>
    /// Píldora de estado clicable: punto de color + texto. Alterna pausa desde
    /// el header, igual que el botón del pie.
    /// </summary>
    internal sealed class StatusBadge : Control
    {
        private StatusKind _kind = StatusKind.Listening;
        private bool _hover;

        public StatusBadge()
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);

            Height = 26;
            Font = Theme.Badge;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Text = "Escuchando";
        }

        public StatusKind Kind => _kind;

        public void SetState(StatusKind kind, string text)
        {
            _kind = kind;
            Text = text;
            AutoFit();
            Invalidate();
        }

        public void AutoFit()
        {
            var textWidth = TextRenderer.MeasureText(Text, Font).Width;
            Width = Dpi.Scale(this, 10) + Dpi.Scale(this, 6) + Dpi.Scale(this, 6) +
                    textWidth + Dpi.Scale(this, 12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? Theme.Background);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var (background, foreground) = Palette();
            var radius = Height / 2;
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using var path = CardPanel.CreatePath(bounds, radius);
            using var brush = new SolidBrush(background);
            graphics.FillPath(brush, path);

            if (_hover)
            {
                using var pen = new Pen(Color.FromArgb(60, foreground));
                graphics.DrawPath(pen, path);
            }

            var dotSize = Dpi.Scale(this, 6);
            var dotX = Dpi.Scale(this, 10);
            var dotY = (Height - dotSize) / 2;
            using (var dotBrush = new SolidBrush(foreground))
                graphics.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);

            var textX = dotX + dotSize + Dpi.Scale(this, 6);
            TextRenderer.DrawText(
                graphics,
                Text,
                Font,
                new Rectangle(textX, 0, Math.Max(1, Width - textX), Height),
                foreground,
                TextFormatFlags.NoPadding |
                TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.Left);

            if (Focused && ShowFocusCues)
            {
                var focusBounds = new Rectangle(2, 2, Width - 5, Height - 5);
                using var focusPath = CardPanel.CreatePath(focusBounds, Math.Max(2, radius - 2));
                using var focusPen = new Pen(Color.FromArgb(120, foreground));
                graphics.DrawPath(focusPen, focusPath);
            }
        }

        private (Color Background, Color Foreground) Palette() => _kind switch
        {
            StatusKind.Paused => (Theme.PausedBackground, Theme.PausedText),
            StatusKind.Processing => (Theme.ProcessingBackground, Theme.ProcessingText),
            _ => (Theme.ListeningBackground, Theme.ListeningText),
        };

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter)
            {
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }

            base.OnKeyUp(e);
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }
    }
}
