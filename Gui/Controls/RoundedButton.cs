using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HanScan.Gui.Controls
{
    internal enum ButtonVariant
    {
        Primary,
        Secondary,
        Ghost,
        Danger,
        Success,
    }

    /// <summary>
    /// Botón dibujado a mano con esquinas redondeadas, icono opcional y estados
    /// de hover, presión, foco y deshabilitado.
    /// </summary>
    internal sealed class RoundedButton : Control
    {
        private ButtonVariant _variant = ButtonVariant.Secondary;
        private Font _glyphFont = Theme.Icon9;
        private bool _hover;
        private bool _pressed;

        public RoundedButton()
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);

            Size = new Size(110, 34);
            Font = Theme.Button;
            ForeColor = Theme.PrimaryText;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ButtonVariant Variant
        {
            get => _variant;
            set
            {
                if (_variant == value)
                    return;

                _variant = value;
                Invalidate();
            }
        }

        /// <summary>Glifo del icono. Vacío si el botón es solo texto.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Glyph
        {
            get => _glyph;
            set
            {
                var next = value ?? string.Empty;
                if (_glyph == next)
                    return;

                _glyph = next;
                Invalidate();
            }
        }

        private string _glyph = string.Empty;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Font GlyphFont
        {
            get => _glyphFont;
            set
            {
                if (_glyphFont == value)
                    return;

                _glyphFont = value;
                Invalidate();
            }
        }

        /// <summary>
        /// Permite usar <see cref="Control.Text"/> como nombre accesible sin
        /// dibujarlo, útil para los botones que muestran solo un icono.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowText { get; set; } = true;

        public void PerformClick()
        {
            if (Enabled)
                OnClick(EventArgs.Empty);
        }

        protected override AccessibleObject CreateAccessibilityInstance() =>
            new RoundedButtonAccessibleObject(this);

        private sealed class RoundedButtonAccessibleObject : ControlAccessibleObject
        {
            private readonly RoundedButton _owner;

            public RoundedButtonAccessibleObject(RoundedButton owner)
                : base(owner)
            {
                _owner = owner;
            }

            public override string? Name
            {
                get => string.IsNullOrWhiteSpace(_owner.AccessibleName)
                    ? _owner.Text
                    : _owner.AccessibleName;
                set => base.Name = value;
            }

            public override AccessibleRole Role => AccessibleRole.PushButton;

            public override string? DefaultAction => "Presionar";

            public override void DoDefaultAction()
            {
                if (_owner.Enabled)
                    _owner.PerformClick();
            }

            public override AccessibleStates State
            {
                get
                {
                    var state = base.State;
                    return _owner.Enabled
                        ? state & ~AccessibleStates.Unavailable
                        : state | AccessibleStates.Unavailable;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? Theme.Card);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var radius = Math.Min(
                Dpi.Scale(this, 6),
                Math.Min(Width, Height) / 2);

            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using var path = CardPanel.CreatePath(bounds, radius);
            var (background, border, foreground) = Palette();

            using (var brush = new SolidBrush(background))
                graphics.FillPath(brush, path);

            using (var pen = new Pen(border))
                graphics.DrawPath(pen, path);

            var padding = Dpi.Scale(this, 10);
            var glyphWidth = string.IsNullOrEmpty(_glyph)
                ? 0
                : TextRenderer.MeasureText(_glyph, _glyphFont).Width;
            var textWidth = !ShowText || string.IsNullOrEmpty(Text)
                ? 0
                : TextRenderer.MeasureText(Text, Font).Width;
            var gap = glyphWidth > 0 && textWidth > 0 ? Dpi.Scale(this, 6) : 0;

            var contentWidth = glyphWidth + gap + textWidth;
            var startX = Math.Max(padding, (Width - contentWidth) / 2);
            var flags = TextFormatFlags.NoPadding |
                        TextFormatFlags.SingleLine |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.Left;

            if (glyphWidth > 0)
            {
                TextRenderer.DrawText(
                    graphics,
                    _glyph,
                    _glyphFont,
                    new Rectangle(startX, 0, glyphWidth, Height),
                    foreground,
                    flags);
            }

            if (textWidth > 0)
            {
                TextRenderer.DrawText(
                    graphics,
                    Text,
                    Font,
                    new Rectangle(startX + glyphWidth + gap, 0, textWidth + 2, Height),
                    foreground,
                    flags);
            }

            if (Focused && ShowFocusCues && Enabled)
            {
                var focusBounds = new Rectangle(2, 2, Width - 5, Height - 5);
                using var focusPath = CardPanel.CreatePath(focusBounds, Math.Max(2, radius - 2));
                using var focusPen = new Pen(
                    _variant == ButtonVariant.Primary ? Color.White : Theme.Accent,
                    1f)
                {
                    DashStyle = DashStyle.Dot,
                };
                graphics.DrawPath(focusPen, focusPath);
            }
        }

        private (Color Background, Color Border, Color Foreground) Palette()
        {
            if (!Enabled)
                return (Theme.Subtle, Theme.Border, Theme.DisabledText);

            return _variant switch
            {
                ButtonVariant.Primary => (
                    _pressed ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent,
                    _pressed ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent,
                    Color.White),

                ButtonVariant.Ghost => (
                    _hover || _pressed ? Theme.Background : Theme.Subtle,
                    Theme.Border,
                    Theme.SecondaryText),

                ButtonVariant.Danger => (
                    _hover || _pressed ? Color.FromArgb(254, 242, 242) : Theme.Card,
                    _hover || _pressed ? Color.FromArgb(252, 165, 165) : Theme.StrongBorder,
                    _hover || _pressed ? Theme.Error : Theme.SecondaryText),

                ButtonVariant.Success => (
                    Theme.SuccessBackground,
                    Theme.SuccessBorder,
                    Theme.SuccessText),

                _ => (
                    _hover || _pressed ? Theme.Background : Theme.Card,
                    Theme.StrongBorder,
                    Color.FromArgb(55, 65, 81)),
            };
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                _pressed = true;
                Focus();
                Invalidate();
            }

            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter)
            {
                _pressed = true;
                Invalidate();
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter)
            {
                _pressed = false;
                Invalidate();
                PerformClick();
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
            _pressed = false;
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }
    }
}
