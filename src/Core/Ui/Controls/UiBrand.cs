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
                ControlStyles.UserPaint,
                true);
            Size = new Size(44, 44);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = FaxTheme.CreateRoundedRect(rect, 11);
            using var brush = new LinearGradientBrush(rect, FaxTheme.Primary, FaxTheme.BrandGradientEnd, 135f);
            g.FillPath(brush, path);

            TextRenderer.DrawText(
                g,
                "\uE749",
                FaxTheme.IconFontLg,
                rect,
                Color.White,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix);
        }
    }
}

