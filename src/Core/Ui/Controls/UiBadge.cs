using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public sealed class UiBadge : Control
    {
        private SemanticStatus _status = SemanticStatus.Neutral;
        private bool _autoFit = true;

        public UiBadge()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            Font = FaxTheme.SmallBold;
            Size = new Size(96, 28);
            MinimumSize = new Size(56, 26);
        }

        public SemanticStatus Status
        {
            get => _status;
            set { _status = value; UpdateWidth(); Invalidate(); }
        }

        public bool AutoFitWidth
        {
            get => _autoFit;
            set { _autoFit = value; if (value) UpdateWidth(); }
        }

        public override string Text
        {
            get => base.Text;
            set
            {
                base.Text = value ?? string.Empty;
                UpdateWidth();
                Invalidate();
            }
        }

        private void UpdateWidth()
        {
            if (!_autoFit)
                return;

            var style = FaxTheme.Status(_status);
            var display = string.IsNullOrWhiteSpace(Text)
                ? style.IconGlyph
                : $"{style.IconGlyph}  {Text}";
            var measured = TextRenderer.MeasureText(display, Font).Width;
            var target = Math.Max(MinimumSize.Width, measured + 26);
            if (Width != target)
                Width = target;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var style = FaxTheme.Status(_status);
            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            var radius = Math.Max(4, rect.Height / 2);

            using (var path = FaxTheme.CreateRoundedRect(rect, radius))
            {
                using (var brush = new SolidBrush(style.BackColor))
                    g.FillPath(brush, path);
                using var pen = new Pen(style.BorderColor, 1f);
                g.DrawPath(pen, path);
            }

            var text = string.IsNullOrWhiteSpace(Text)
                ? style.IconGlyph
                : $"{style.IconGlyph}  {Text}";

            TextRenderer.DrawText(
                g,
                text,
                Font,
                rect,
                style.ForeColor,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.RightToLeft |
                TextFormatFlags.NoPrefix);
        }
    }

    public enum UiBannerKind
    {
        Info,
        Success,
        Warning,
        Danger
    }

    public sealed class UiBanner : Panel
    {
        private const int HorizontalPadding = 16;
        private readonly Label _label;
        private UiBannerKind _kind = UiBannerKind.Info;
        private string _message = string.Empty;

        public UiBanner()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Top;
            AutoSize = false;
            Height = 44;
            MinimumSize = new Size(200, 44);
            Padding = new Padding(HorizontalPadding, 10, HorizontalPadding, 10);
            Visible = false;

            _label = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Font = FaxTheme.BodyBold,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            Controls.Add(_label);
            ApplyStyle();
        }

        public UiBannerKind Kind
        {
            get => _kind;
            set { _kind = value; ApplyStyle(); Invalidate(); }
        }

        public void ShowMessage(UiBannerKind kind, string message)
        {
            _kind = kind;
            _message = message ?? string.Empty;
            _label.Text = _message;
            ApplyStyle();
            Visible = true;
            AdjustHeight();
            Invalidate();
        }

        public void Clear()
        {
            _message = string.Empty;
            _label.Text = string.Empty;
            Visible = false;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            AdjustHeight();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (BackColor == Color.Transparent)
                base.OnPaintBackground(e);
            else
                g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var (_, back, border) = GetColors();
            var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusControl);
            using (var brush = new SolidBrush(back))
                g.FillPath(brush, path);
            using var pen = new Pen(border, 1f);
            g.DrawPath(pen, path);
        }

        private void AdjustHeight()
        {
            if (!Visible)
                return;

            var width = Math.Max(120, ClientSize.Width - Padding.Horizontal);
            var measured = TextRenderer.MeasureText(
                _message,
                FaxTheme.BodyBold,
                new Size(width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix);
            var target = Math.Max(44, measured.Height + Padding.Vertical + 8);
            if (Height != target)
                Height = target;
        }

        private void ApplyStyle()
        {
            var (fore, back, _) = GetColors();
            _label.ForeColor = fore;
            _label.BackColor = back;
        }

        private (Color Fore, Color Back, Color Border) GetColors() => _kind switch
        {
            UiBannerKind.Success => (FaxTheme.SuccessText, FaxTheme.SuccessSoft, FaxTheme.SuccessBorder),
            UiBannerKind.Warning => (FaxTheme.WarningText, FaxTheme.WarningSoft, FaxTheme.WarningBorder),
            UiBannerKind.Danger => (FaxTheme.DangerText, FaxTheme.DangerSoft, FaxTheme.DangerBorder),
            _ => (FaxTheme.InfoText, FaxTheme.InfoSoft, FaxTheme.InfoBorder)
        };
    }
}

