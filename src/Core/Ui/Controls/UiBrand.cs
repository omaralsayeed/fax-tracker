using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    /// <summary>Small rounded brand emblem painted with the product gradient.</summary>
    public sealed class UiBrandMark : Control
    {
        public UiBrandMark()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            Size = new Size(44, 44);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (BackColor == Color.Transparent)
                base.OnPaintBackground(e);
            else
                g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            var radius = Math.Max(8, Math.Min(18, Math.Min(Width, Height) / 4));
            using var path = FaxTheme.CreateRoundedRect(rect, radius);
            using var brush = new LinearGradientBrush(rect, FaxTheme.Primary, FaxTheme.PrimaryHover, 135f);
            g.FillPath(brush, path);

            using var subtleBorder = new Pen(Color.FromArgb(40, 255, 255, 255), 1f);
            g.DrawPath(subtleBorder, path);

            var iconSize = Math.Max(14f, Math.Min(34f, Math.Min(Width, Height) * 0.40f));
            UiIcons.DrawGlyph(g, UiIcons.Fax, iconSize, rect, Color.White);
        }
    }
}

