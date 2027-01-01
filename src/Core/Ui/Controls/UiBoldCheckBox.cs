using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    /// <summary>
    /// Bold checkbox drawn with GDI+ so Latin names stay bold inside RTL forms.
    /// The box sits at the visual right edge and the text sits to its left.
    /// </summary>
    public sealed class UiBoldCheckBox : Control
    {
        private const int BoxSize = 20;
        private bool _checked;
        private bool _locked;
        private bool _hovered;

        public UiBoldCheckBox()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.Selectable |
                ControlStyles.UserPaint,
                true);
            RightToLeft = RightToLeft.Yes;
            BackColor = Color.Transparent;
            Font = FaxTheme.BodyBold;
            ForeColor = FaxTheme.Foreground;
            Cursor = Cursors.Hand;
        }

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool Locked
        {
            get => _locked;
            set
            {
                _locked = value;
                Cursor = value ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
        }

        public event EventHandler? CheckedChanged;

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!_locked)
                Checked = !Checked;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && !_locked)
            {
                e.Handled = true;
                Checked = !Checked;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            base.OnPaintBackground(e);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var box = new Rectangle(
                Math.Max(0, Width - 4 - BoxSize),
                Math.Max(0, (Height - BoxSize) / 2),
                BoxSize,
                BoxSize);

            var fill = _checked
                ? (_locked ? Color.FromArgb(170, FaxTheme.Primary) : FaxTheme.Primary)
                : FaxTheme.InputBack;
            var borderColor = _checked
                ? fill
                : (_hovered && !_locked ? FaxTheme.Primary : FaxTheme.BorderStrong);

            using (var path = FaxTheme.CreateRoundedRect(box, 5))
            {
                using (var brush = new SolidBrush(fill))
                    g.FillPath(brush, path);
                using (var pen = new Pen(borderColor, 1.6f))
                    g.DrawPath(pen, path);
            }

            if (_checked)
            {
                using var tick = new Pen(Color.White, 2.2f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                var cx = box.Left + box.Width / 2f;
                var cy = box.Top + box.Height / 2f;
                g.DrawLines(tick, new[]
                {
                    new PointF(cx - 4.5f, cy + 0.5f),
                    new PointF(cx - 1.2f, cy + 4f),
                    new PointF(cx + 5f, cy - 3.5f)
                });
            }

            if (Focused)
            {
                var focusRect = Rectangle.Inflate(box, 2, 2);
                using var focusPath = FaxTheme.CreateRoundedRect(focusRect, 7);
                using var focusPen = new Pen(Color.FromArgb(140, FaxTheme.Primary), 1.6f);
                g.DrawPath(focusPen, focusPath);
            }

            var textRect = new Rectangle(4, 0, Math.Max(1, box.Left - 12), Height);
            var textColor = _locked ? FaxTheme.MutedForeground : ForeColor;
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textRect,
                textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
