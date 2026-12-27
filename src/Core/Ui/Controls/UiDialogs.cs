using System;
using System.Drawing;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public sealed class UiDialog : FaxForm
    {
        private UiDialog(string title, string message, UiBannerKind kind, bool confirm)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ApplyDialogBounds(null, 460, 230);

            var card = new UiCard { Dock = DockStyle.Fill };
            var banner = new UiBanner { Dock = DockStyle.Top };
            banner.ShowMessage(kind, title);

            var msgLabel = new Label
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.Foreground,
                Text = message,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(0, FaxTheme.Space3, 0, FaxTheme.Space3)
            };

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Color.Transparent
            };

            var okBtn = new UiButton
            {
                Text = confirm ? "نعم، تأكيد" : "حسناً",
                Variant = kind == UiBannerKind.Danger ? UiButtonVariant.Danger : UiButtonVariant.Primary,
                DialogResult = confirm ? DialogResult.Yes : DialogResult.OK,
                Width = 120
            };
            okBtn.Click += (_, _) => Close();
            footer.Controls.Add(okBtn);
            AcceptButton = okBtn;

            if (confirm)
            {
                var cancelBtn = new UiButton
                {
                    Text = "إلغاء",
                    Variant = UiButtonVariant.Outline,
                    DialogResult = DialogResult.No,
                    Width = 100
                };
                cancelBtn.Click += (_, _) => Close();
                footer.Controls.Add(cancelBtn);
                CancelButton = cancelBtn;
            }
            else
            {
                CancelButton = okBtn;
            }

            card.Controls.Add(msgLabel);
            card.Controls.Add(banner);
            card.Controls.Add(footer);
            Controls.Add(card);
        }

        public static void ShowInfo(IWin32Window? owner, string title, string message)
        {
            using var dlg = new UiDialog(title, message, UiBannerKind.Info, confirm: false);
            dlg.ShowDialog(owner);
        }

        public static void ShowSuccess(IWin32Window? owner, string title, string message)
        {
            using var dlg = new UiDialog(title, message, UiBannerKind.Success, confirm: false);
            dlg.ShowDialog(owner);
        }

        public static void ShowWarning(IWin32Window? owner, string title, string message)
        {
            using var dlg = new UiDialog(title, message, UiBannerKind.Warning, confirm: false);
            dlg.ShowDialog(owner);
        }

        public static void ShowError(IWin32Window? owner, string title, string message)
        {
            using var dlg = new UiDialog(title, message, UiBannerKind.Danger, confirm: false);
            dlg.ShowDialog(owner);
        }

        public static bool Confirm(IWin32Window? owner, string title, string message, bool danger = false)
        {
            using var dlg = new UiDialog(title, message, danger ? UiBannerKind.Danger : UiBannerKind.Warning, confirm: true);
            return dlg.ShowDialog(owner) == DialogResult.Yes;
        }
    }

    public static class UiConfirmDialog
    {
        public static bool Show(IWin32Window? owner, string title, string message, bool danger = false) =>
            UiDialog.Confirm(owner, title, message, danger);
    }

    public sealed class UiToast : Form
    {
        private readonly System.Windows.Forms.Timer _timer;

        private UiToast(string message, SemanticStatus status)
        {
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(340, 56);
            BackColor = FaxTheme.Status(status).BackColor;

            var label = new Label
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.BodyBold,
                ForeColor = FaxTheme.Status(status).ForeColor,
                Text = $"{FaxTheme.Status(status).IconGlyph}  {message}",
                TextAlign = ContentAlignment.MiddleCenter
            };
            Controls.Add(label);

            _timer = new System.Windows.Forms.Timer { Interval = 2600 };
            _timer.Tick += (_, _) => Close();
        }

        public static void ShowToast(Form? owner, string message, SemanticStatus status = SemanticStatus.Delivered)
        {
            var toast = new UiToast(message, status);
            var area = owner != null
                ? Screen.FromControl(owner).WorkingArea
                : Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
            toast.Location = new Point(area.Left + 24, area.Bottom - toast.Height - 24);
            toast.Show(owner);
            toast._timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
