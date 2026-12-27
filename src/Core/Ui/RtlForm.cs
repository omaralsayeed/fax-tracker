using System.Drawing;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui
{
    public class RtlForm : Form
    {
        public RtlForm()
        {
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = FaxTheme.Body;
            BackColor = FaxTheme.Background;
            ForeColor = FaxTheme.Foreground;
            DoubleBuffered = true;
            KeyPreview = true;
            MinimumSize = new Size(320, 200);
        }
    }
}
