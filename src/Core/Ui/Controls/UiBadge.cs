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

        public UiBadge()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            Font = FaxTheme.CaptionBold;
            Size = new Size(110, 28);
            MinimumSize = new Size(64, 26);
        }

        public SemanticStatus Status
        {
            get => _status;
            set { _status = value; Invalidate(); }
        }

        public override string Text
        {
            get => base.Text;
            set
            {
                base.Text = value ?? string.Empty;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var style = FaxTheme.Status(_status);
            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));

            using (var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusPill))
            {
                using (var brush = new SolidBrush(style.BackColor))
                    g.FillPath(brush, path);
                using var pen = new Pen(style.BorderColor, 1f);
                g.DrawPath(pen, path);
            }

            var text = string.IsNullOrWhiteSpace(Text)
                ? style.IconGlyph
                : $"{style.IconGlyph} {Text}";

            TextRenderer.DrawText(
                g,
                text,
                Font,
                rect,
                style.ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.RightToLeft);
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
        private readonly Label _label;
        private UiBannerKind _kind = UiBannerKind.Info;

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
            AutoSize = true;
            MinimumSize = new Size(200, 40);
            Padding = new Padding(FaxTheme.Space4, FaxTheme.Space2, FaxTheme.Space4, FaxTheme.Space2);
            Visible = false;

            _label = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Font = FaxTheme.BodyBold,
                TextAlign = ContentAlignment.MiddleLeft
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
            _label.Text = message;
            ApplyStyle();
            Visible = true;
            Invalidate();
        }

        public void Clear()
        {
            _label.Text = string.Empty;
            Visible = false;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var (_, back, border) = GetColors();
            var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusControl);
            using (var brush = new SolidBrush(back))
                g.FillPath(brush, path);
            using var pen = new Pen(border, 1f);
            g.DrawPath(pen, path);
        }

        private void ApplyStyle()
        {
            var (fore, back, _) = GetColors();
            _label.ForeColor = fore;
            _label.BackColor = back;
        }

        private (Color Fore, Color Back, Color Border) GetColors() => _kind switch
        {
            UiBannerKind.Success => (FaxTheme.Success, FaxTheme.SuccessSoft, Color.FromArgb(167, 243, 208)),
            UiBannerKind.Warning => (FaxTheme.Warning, FaxTheme.WarningSoft, Color.FromArgb(253, 230, 138)),
            UiBannerKind.Danger => (FaxTheme.Danger, FaxTheme.DangerSoft, Color.FromArgb(254, 202, 202)),
            _ => (FaxTheme.Info, FaxTheme.InfoSoft, Color.FromArgb(191, 219, 254))
        };
    }
}
