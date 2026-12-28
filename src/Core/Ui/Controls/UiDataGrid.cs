using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public class UiDataGrid : DataGridView
    {
        public UiDataGrid()
        {
            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackgroundColor = FaxTheme.Surface;
            BorderStyle = BorderStyle.None;
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            GridColor = FaxTheme.Border;

            EnableHeadersVisualStyles = false;
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = FaxTheme.SurfaceMuted,
                ForeColor = FaxTheme.MutedForeground,
                Font = FaxTheme.CaptionBold,
                Padding = new Padding(FaxTheme.Space1, 0, FaxTheme.Space1, 0),
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                SelectionBackColor = FaxTheme.SurfaceMuted,
                SelectionForeColor = FaxTheme.MutedForeground
            };
            ColumnHeadersHeight = 40;
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

            DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = FaxTheme.Surface,
                ForeColor = FaxTheme.Foreground,
                SelectionBackColor = FaxTheme.PrimarySoft,
                SelectionForeColor = FaxTheme.Foreground,
                Font = FaxTheme.TableFont,
                Padding = new Padding(FaxTheme.Space2, 2, FaxTheme.Space2, 2),
                WrapMode = DataGridViewTriState.False
            };

            AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = FaxTheme.RowAlt,
                ForeColor = FaxTheme.Foreground,
                SelectionBackColor = FaxTheme.PrimarySoft,
                SelectionForeColor = FaxTheme.Foreground,
                Font = FaxTheme.TableFont,
                Padding = new Padding(FaxTheme.Space2, 2, FaxTheme.Space2, 2),
                WrapMode = DataGridViewTriState.False
            };

            RowHeadersVisible = false;
            RowTemplate.Height = 44;
            AllowUserToAddRows = false;
            AllowUserToDeleteRows = false;
            AllowUserToResizeRows = false;
            AllowUserToResizeColumns = false;
            MultiSelect = false;
            SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            DoubleBuffered = true;
            ShowCellToolTips = true;
        }
    }

    /// <summary>Shared small painters used by grids to draw chips/pills consistently.</summary>
    public static class UiGridPaint
    {
        public static void PaintRowBackground(DataGridView grid, Graphics g, Rectangle bounds, bool selected, bool alternate)
        {
            var back = selected
                ? FaxTheme.PrimarySoft
                : alternate ? FaxTheme.RowAlt : FaxTheme.Surface;
            using var brush = new SolidBrush(back);
            g.FillRectangle(brush, bounds);
        }

        public static void PaintPill(
            Graphics g,
            Rectangle cellBounds,
            string text,
            SemanticStatus status,
            Font? font = null,
            bool alignStart = false)
        {
            var style = FaxTheme.Status(status);
            font ??= FaxTheme.SmallBold;
            var measured = TextRenderer.MeasureText(text, font).Width;
            var width = System.Math.Min(System.Math.Max(44, measured + 20), System.Math.Max(30, cellBounds.Width - 12));
            var height = System.Math.Min(26, System.Math.Max(20, cellBounds.Height - 12));
            var x = alignStart
                ? cellBounds.Right - width - 8
                : cellBounds.Left + (cellBounds.Width - width) / 2;
            var rect = new Rectangle(x, cellBounds.Top + (cellBounds.Height - height) / 2, width, height);

            var previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = FaxTheme.CreateRoundedRect(rect, height / 2))
            {
                using var back = new SolidBrush(style.BackColor);
                g.FillPath(back, path);
                using var pen = new Pen(style.BorderColor, 1f);
                g.DrawPath(pen, path);
            }
            g.SmoothingMode = previous;

            TextRenderer.DrawText(
                g,
                text,
                font,
                rect,
                style.ForeColor,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.RightToLeft |
                TextFormatFlags.NoPrefix);
        }

        public static void PaintPill(
            Graphics g,
            Rectangle bounds,
            string text,
            Color backColor,
            Color foreColor,
            Color borderColor,
            Font? font = null)
        {
            font ??= FaxTheme.SmallBold;
            var height = System.Math.Min(28, System.Math.Max(22, bounds.Height));
            var rect = new Rectangle(bounds.X, bounds.Y + (bounds.Height - height) / 2, bounds.Width, height);
            var previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = FaxTheme.CreateRoundedRect(rect, height / 2))
            {
                using var back = new SolidBrush(backColor);
                g.FillPath(back, path);
                using var pen = new Pen(borderColor, 1f);
                g.DrawPath(pen, path);
            }
            g.SmoothingMode = previous;
            TextRenderer.DrawText(
                g,
                text,
                font,
                rect,
                foreColor,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.RightToLeft |
                TextFormatFlags.NoPrefix);
        }
    }
}



