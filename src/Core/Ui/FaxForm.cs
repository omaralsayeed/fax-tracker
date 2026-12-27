using System;
using System.Drawing;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui
{
    public class FaxForm : RtlForm
    {
        private UiBreakpoint _currentBreakpoint = UiBreakpoint.Expanded;

        public FaxForm()
        {
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(FaxTheme.Space4);
            Resize += (_, _) => UpdateBreakpoint();
            Shown += (_, _) => UpdateBreakpoint();
        }

        public UiBreakpoint CurrentBreakpoint => _currentBreakpoint;

        public event EventHandler<UiBreakpoint>? BreakpointChanged;

        public void ApplyDialogBounds(Form? owner, int preferredWidth, int preferredHeight)
        {
            var area = owner != null
                ? Screen.FromControl(owner).WorkingArea
                : Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);

            var maxW = (int)(area.Width * 0.90);
            var maxH = (int)(area.Height * 0.90);

            var w = Math.Min(preferredWidth, maxW);
            var h = Math.Min(preferredHeight, maxH);

            ClientSize = new Size(Math.Max(360, w), Math.Max(260, h));
            StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
        }

        protected virtual void OnBreakpointChanged(UiBreakpoint breakpoint)
        {
            BreakpointChanged?.Invoke(this, breakpoint);
        }

        private void UpdateBreakpoint()
        {
            if (!IsHandleCreated)
                return;

            var next = UiBreakpoints.For(ClientSize.Width);
            if (next != _currentBreakpoint)
            {
                _currentBreakpoint = next;
                OnBreakpointChanged(next);
            }
        }
    }
}
