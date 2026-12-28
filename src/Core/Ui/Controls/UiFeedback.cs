using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public sealed class UiEmptyState : Panel
    {
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private const int IconSize = 64;

        public UiEmptyState()
        {
            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.Surface;
            Dock = DockStyle.Fill;

            _titleLabel = new Label
            {
                AutoSize = false,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "لا توجد بيانات للعرض",
                UseMnemonic = false
            };

            _subtitleLabel = new Label
            {
                AutoSize = false,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "جرّب تعديل معايير البحث أو إضافة سجل جديد.",
                UseMnemonic = false
            };

            Controls.Add(_subtitleLabel);
            Controls.Add(_titleLabel);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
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
                PerformLayout();
            }
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_titleLabel == null || _subtitleLabel == null)
                return;

            var width = Math.Min(Math.Max(240, ClientSize.Width - 48), 520);
            var x = Math.Max(0, (ClientSize.Width - width) / 2);
            var contentHeight = 30 + (_subtitleLabel.Visible ? 28 : 0);
            var top = Math.Max(IconSize + 24, (ClientSize.Height - (IconSize + 18 + contentHeight)) / 2);
            var iconTop = top;
            var labelTop = iconTop + IconSize + 18;

            _titleLabel.SetBounds(x, labelTop, width, 30);
            _subtitleLabel.SetBounds(x, labelTop + 30, width, 28);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var contentHeight = 30 + (_subtitleLabel.Visible ? 28 : 0);
            var top = Math.Max(IconSize + 24, (ClientSize.Height - (IconSize + 18 + contentHeight)) / 2);
            var rect = new Rectangle((ClientSize.Width - IconSize) / 2, top, IconSize, IconSize);
            using var circle = new SolidBrush(FaxTheme.PrimarySoft);
            g.FillEllipse(circle, rect);
            using var iconFont = new Font("Segoe MDL2 Assets", 20f, FontStyle.Regular, GraphicsUnit.Point);
            TextRenderer.DrawText(
                g,
                "\uE7BA",
                iconFont,
                rect,
                FaxTheme.Primary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    public sealed class UiSpinner : Control
    {
        private readonly System.Windows.Forms.Timer _timer;
        private int _angle;

        public UiSpinner()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            Size = new Size(28, 28);
            _timer = new System.Windows.Forms.Timer { Interval = 45 };
            _timer.Tick += (_, _) =>
            {
                _angle = (_angle + 24) % 360;
                Invalidate();
            };
        }

        public bool Active
        {
            get => _timer.Enabled;
            set
            {
                _timer.Enabled = value;
                Visible = value;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var rect = new Rectangle(3, 3, Math.Max(4, Width - 7), Math.Max(4, Height - 7));
            using var trackPen = new Pen(FaxTheme.Border, 3f);
            g.DrawEllipse(trackPen, rect);

            using var arcPen = new Pen(FaxTheme.Primary, 3f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawArc(arcPen, rect, _angle, 100);
        }
    }

    public sealed class UiSkeleton : Panel
    {
        public UiSkeleton()
        {
            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.Surface;
            Padding = new Padding(FaxTheme.Space4);

            for (var i = 0; i < 5; i++)
            {
                Controls.Add(new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 32,
                    BackColor = i % 2 == 0 ? FaxTheme.SurfaceMuted : FaxTheme.Background,
                    Margin = new Padding(0, 0, 0, FaxTheme.Space2)
                });
                Controls.Add(new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 8,
                    BackColor = FaxTheme.Surface
                });
            }
        }
    }
}
