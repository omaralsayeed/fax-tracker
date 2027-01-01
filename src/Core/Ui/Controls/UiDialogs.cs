using System;
using System.Drawing;
using System.Media;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public sealed class UiDialog : FaxForm
    {
        private UiDialog(
            string title,
            string message,
            UiBannerKind kind,
            bool confirm,
            string? confirmText = null,
            string? cancelText = null)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ApplyDialogBounds(null, 480, 236);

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
                Height = 50,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 4, 0, 0)
            };

            var okBtn = new UiButton
            {
                Text = confirm ? (string.IsNullOrWhiteSpace(confirmText) ? "نعم، تأكيد" : confirmText!) : "حسناً",
                Variant = kind == UiBannerKind.Danger ? UiButtonVariant.Danger : UiButtonVariant.Primary,
                DialogResult = confirm ? DialogResult.Yes : DialogResult.OK,
                Margin = new Padding(0, 0, FaxTheme.Space2, 0)
            };
            okBtn.FitWidth(120, 28);
            okBtn.Click += (_, _) => Close();
            footer.Controls.Add(okBtn);
            AcceptButton = okBtn;

            if (confirm)
            {
                var cancelBtn = new UiButton
                {
                    Text = string.IsNullOrWhiteSpace(cancelText) ? "إلغاء" : cancelText!,
                    Variant = UiButtonVariant.Outline,
                    DialogResult = DialogResult.No,
                    Margin = new Padding(0, 0, FaxTheme.Space2, 0)
                };
                cancelBtn.FitWidth(100, 28);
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

        public static bool Confirm(IWin32Window? owner, string title, string message, bool danger = false) =>
            Confirm(owner, title, message, "نعم، تأكيد", "إلغاء", danger);

        public static bool Confirm(
            IWin32Window? owner,
            string title,
            string message,
            string confirmText,
            string cancelText,
            bool danger = false)
        {
            using var dlg = new UiDialog(
                title,
                message,
                danger ? UiBannerKind.Danger : UiBannerKind.Warning,
                confirm: true,
                confirmText: confirmText,
                cancelText: cancelText);
            return dlg.ShowDialog(owner) == DialogResult.Yes;
        }
    }

    public static class UiConfirmDialog
    {
        public static bool Show(IWin32Window? owner, string title, string message, bool danger = false) =>
            UiDialog.Confirm(owner, title, message, danger);

        public static bool Show(
            IWin32Window? owner,
            string title,
            string message,
            string confirmText,
            string cancelText,
            bool danger = false) =>
            UiDialog.Confirm(owner, title, message, confirmText, cancelText, danger);
    }

    public sealed class UiToast : Form
    {
        private readonly System.Windows.Forms.Timer _timer;
        private readonly bool _drawBorder;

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
                Font = FaxTheme.NotificationTitleFont,
                ForeColor = FaxTheme.Status(status).ForeColor,
                Text = $"{FaxTheme.Status(status).IconGlyph}  {message}",
                TextAlign = ContentAlignment.MiddleCenter
            };
            Controls.Add(label);

            _timer = new System.Windows.Forms.Timer { Interval = 2600 };
            _timer.Tick += (_, _) => Close();
        }

        private UiToast(string title, string message, SemanticStatus status, Action? onClick, int autoDismissMs)
        {
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = FaxTheme.Surface;
            Font = FaxTheme.Body;
            Size = new Size(360, 92);
            DoubleBuffered = true;
            _drawBorder = true;

            var style = FaxTheme.Status(status);
            var accent = new Panel { Dock = DockStyle.Right, Width = 6, BackColor = style.ForeColor };
            var body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = FaxTheme.Surface,
                Padding = new Padding(14, 10, 14, 10)
            };
            var titleLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Font = FaxTheme.NotificationTitleFont,
                ForeColor = style.ForeColor,
                BackColor = FaxTheme.Surface,
                Text = $"{style.IconGlyph}  {title}",
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            var messageLabel = new Label
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.NotificationFont,
                ForeColor = FaxTheme.Foreground,
                BackColor = FaxTheme.Surface,
                Text = message,
                TextAlign = ContentAlignment.TopLeft,
                AutoEllipsis = true
            };

            body.Controls.Add(messageLabel);
            body.Controls.Add(titleLabel);
            Controls.Add(body);
            Controls.Add(accent);

            if (onClick != null)
            {
                Cursor = Cursors.Hand;
                EventHandler handler = (_, _) =>
                {
                    var callback = onClick;
                    Close();
                    callback();
                };
                Click += handler;
                body.Click += handler;
                titleLabel.Click += handler;
                messageLabel.Click += handler;
            }

            _timer = new System.Windows.Forms.Timer { Interval = autoDismissMs > 0 ? autoDismissMs : 6000 };
            _timer.Tick += (_, _) => Close();
            Shown += (_, _) => _timer.Start();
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

        /// <summary>
        /// Shows a themed, borderless, topmost RTL notification near the tray.
        /// The optional click callback runs after the popup closes (e.g. to open a fax).
        /// </summary>
        public static void ShowInteractive(
            IWin32Window? owner,
            string title,
            string message,
            SemanticStatus status = SemanticStatus.Delivered,
            Action? onClick = null,
            int autoDismissMs = 6000,
            bool playSound = true)
        {
            var toast = new UiToast(title, message, status, onClick, autoDismissMs);
            var screen = owner != null ? Screen.FromHandle(owner.Handle) : Screen.PrimaryScreen;
            var area = screen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
            toast.Location = new Point(area.Right - toast.Width - 16, area.Bottom - toast.Height - 16);
            toast.Show();
            if (playSound)
            {
                try
                {
                    SystemSounds.Asterisk.Play();
                }
                catch
                {
                    // Sound is best-effort (e.g. no audio device).
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_drawBorder)
            {
                using var pen = new Pen(FaxTheme.Border, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
