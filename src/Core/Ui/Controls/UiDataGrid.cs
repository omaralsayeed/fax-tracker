using System.Drawing;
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
                ForeColor = FaxTheme.Foreground,
                Font = FaxTheme.BodyBold,
                Padding = new Padding(FaxTheme.Space2),
                Alignment = DataGridViewContentAlignment.MiddleLeft
            };
            ColumnHeadersHeight = 42;
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

            DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = FaxTheme.Surface,
                ForeColor = FaxTheme.Foreground,
                SelectionBackColor = FaxTheme.PrimarySoft,
                SelectionForeColor = FaxTheme.Foreground,
                Font = FaxTheme.Body,
                Padding = new Padding(FaxTheme.Space2, 4, FaxTheme.Space2, 4)
            };

            AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = FaxTheme.Background,
                ForeColor = FaxTheme.Foreground,
                SelectionBackColor = FaxTheme.PrimarySoft,
                SelectionForeColor = FaxTheme.Foreground,
                Font = FaxTheme.Body
            };

            RowHeadersVisible = false;
            RowTemplate.Height = 40;
            AllowUserToAddRows = false;
            AllowUserToDeleteRows = false;
            AllowUserToResizeRows = false;
            MultiSelect = false;
            SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            DoubleBuffered = true;
        }
    }
}
