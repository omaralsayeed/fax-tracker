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
            using (var shadowBrush = new SolidBrush(Color.FromArgb(14, 15, 23, 42)))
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
                Font = FaxTheme.HeadingMd,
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
