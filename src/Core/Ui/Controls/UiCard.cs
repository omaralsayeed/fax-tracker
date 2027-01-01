using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public class UiCard : Panel
    {
        private Color _cardColor = FaxTheme.Surface;
        private Color _borderColor = FaxTheme.Border;

        public UiCard()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.Surface;
            ForeColor = FaxTheme.Foreground;
            Padding = new Padding(FaxTheme.Space4);
        }

        public Color CardColor
        {
            get => _cardColor;
            set { _cardColor = value; BackColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get => _borderColor;
            set { _borderColor = value; Invalidate(); }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            var shadowRect = new Rectangle(2, 3, Math.Max(1, Width - 4), Math.Max(1, Height - 4));

            using (var shadowPath = FaxTheme.CreateRoundedRect(shadowRect, FaxTheme.RadiusCard))
            using (var shadowBrush = new SolidBrush(FaxTheme.Shadow))
            {
                g.FillPath(shadowBrush, shadowPath);
            }

            using var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusCard);
            using (var brush = new SolidBrush(_cardColor))
                g.FillPath(brush, path);

            using var pen = new Pen(_borderColor, 1f);
            g.DrawPath(pen, path);
        }
    }

    /// <summary>
    /// Rounded, semi-transparent (glass) card. The parent surface stays visible behind the
    /// translucent fill, so it works over painted backgrounds such as the login picture.
    /// </summary>
    public sealed class UiGlassCard : Panel
    {
        private Color _glassColor = Color.FromArgb(212, 250, 246, 238);
        private Color _borderColor = Color.FromArgb(170, 255, 255, 255);
        private int _cornerRadius = 28;

        public UiGlassCard()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);

            RightToLeft = RightToLeft.Yes;
            BackColor = Color.Transparent;
            ForeColor = FaxTheme.Foreground;
        }

        public Color GlassColor
        {
            get => _glassColor;
            set { _glassColor = value; Invalidate(); }
        }

        public Color CardBorderColor
        {
            get => _borderColor;
            set { _borderColor = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get => _cornerRadius;
            set
            {
                _cornerRadius = Math.Max(0, value);
                UpdateRegion();
                Invalidate();
            }
        }

        /// <summary>
        /// Optional painter for the host surface behind the card. It receives the card Graphics and
        /// the card bounds in the parent client coordinates. When set, the card draws the host
        /// backdrop itself so the area outside the rounded corners matches the host exactly.
        /// </summary>
        public Action<Graphics, Rectangle>? BackdropRenderer { get; set; }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateRegion();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            if (Width <= 0 || Height <= 0)
            {
                Region = null;
                return;
            }

            // Clip the card window to its rounded shape so the host background shows at the corners.
            using var path = FaxTheme.CreateRoundedRect(new Rectangle(0, 0, Width, Height), _cornerRadius);
            Region = new Region(path);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (BackdropRenderer != null)
            {
                BackdropRenderer(g, new Rectangle(Location.X, Location.Y, Width, Height));
            }
            else
            {
                // Paint the parent background through the transparent card.
                base.OnPaintBackground(e);
            }

            var width = Math.Max(1, Width);
            var height = Math.Max(1, Height);
            var radius = _cornerRadius;

            var rect = new Rectangle(1, 1, Math.Max(1, width - 3), Math.Max(1, height - 3));
            using var path = FaxTheme.CreateRoundedRect(rect, radius);
            using (var brush = new SolidBrush(_glassColor))
                g.FillPath(brush, path);

            if (_borderColor.A > 0)
            {
                using var pen = new Pen(_borderColor, 1.6f);
                g.DrawPath(pen, path);
            }
        }
    }

    public sealed class UiStatCard : UiCard
    {
        private readonly Label _titleLabel;
        private readonly Label _valueLabel;
        private readonly Panel _accentBar;

        public UiStatCard()
        {
            Height = 96;
            MinimumSize = new Size(160, 88);
            Padding = new Padding(FaxTheme.Space4, FaxTheme.Space3, FaxTheme.Space4, FaxTheme.Space3);

            _accentBar = new Panel
            {
                Dock = DockStyle.Right,
                Width = 4,
                BackColor = FaxTheme.Primary
            };

            _titleLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _valueLabel = new Label
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.HeadingLg,
                ForeColor = FaxTheme.Foreground,
                TextAlign = ContentAlignment.MiddleLeft
            };

            Controls.Add(_valueLabel);
            Controls.Add(_titleLabel);
            Controls.Add(_accentBar);
        }

        public string Title
        {
            get => _titleLabel.Text;
            set => _titleLabel.Text = value;
        }

        public string Value
        {
            get => _valueLabel.Text;
            set => _valueLabel.Text = value;
        }

        public Color AccentColor
        {
            get => _accentBar.BackColor;
            set => _accentBar.BackColor = value;
        }
    }

    public sealed class UiSectionHeader : Panel
    {
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;

        public UiSectionHeader()
        {
            RightToLeft = RightToLeft.Yes;
            BackColor = Color.Transparent;
            Dock = DockStyle.Top;
            Height = 68;
            Padding = new Padding(0, 0, 0, FaxTheme.Space2);

            _titleLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 36,
                Font = FaxTheme.SectionHeader,
                ForeColor = FaxTheme.Foreground,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _subtitleLabel = new Label
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                TextAlign = ContentAlignment.MiddleLeft
            };

            Controls.Add(_subtitleLabel);
            Controls.Add(_titleLabel);
        }

        public string Title
        {
            get => _titleLabel.Text;
            set => _titleLabel.Text = value;
        }

        public string Subtitle
        {
            get => _subtitleLabel.Text;
            set
            {
                _subtitleLabel.Text = value;
                _subtitleLabel.Visible = !string.IsNullOrWhiteSpace(value);
                Height = _subtitleLabel.Visible ? 68 : 40;
            }
        }
    }
}
