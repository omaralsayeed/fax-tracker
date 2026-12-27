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

        public UiEmptyState()
        {
            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.Surface;
            Dock = DockStyle.Fill;
            Padding = new Padding(FaxTheme.Space6);

            _titleLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 40,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "لا توجد بيانات للعرض"
            };

            _subtitleLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "جرّب تعديل معايير البحث أو إضافة سجل جديد."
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
            set => _subtitleLabel.Text = value;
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
