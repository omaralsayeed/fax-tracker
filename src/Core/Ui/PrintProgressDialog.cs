using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui
{
    public sealed class PrintProgressDialog : FaxForm
    {
        private readonly ProgressBar _progressBar;
        private readonly Label _statusLabel;
        private readonly UiSpinner _spinner;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        private PrintProgressDialog(string title)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ControlBox = false;
            ApplyDialogBounds(null, 460, 210);

            var card = new UiCard { Dock = DockStyle.Fill };

            _spinner = new UiSpinner { Active = true, Dock = DockStyle.Left, Width = 32, Margin = new Padding(4) };
            _statusLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 32,
                Font = FaxTheme.BodyBold,
                ForeColor = FaxTheme.Foreground,
                Text = "جارٍ تجهيز المستندات..."
            };

            _progressBar = new ProgressBar
            {
                Dock = DockStyle.Top,
                Height = 22,
                Minimum = 0,
                Maximum = 100
            };

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Color.Transparent
            };

            var cancelBtn = new UiButton
            {
                Text = "إلغاء",
                Variant = UiButtonVariant.Danger,
                Width = 100
            };
            cancelBtn.Click += (_, _) =>
            {
                cancelBtn.Enabled = false;
                _statusLabel.Text = "جارٍ الإلغاء...";
                _cts.Cancel();
            };
            footer.Controls.Add(cancelBtn);

            card.Controls.Add(footer);
            card.Controls.Add(_progressBar);
            card.Controls.Add(_statusLabel);
            card.Controls.Add(_spinner);
            Controls.Add(card);
        }

        public static async Task<bool> RunAsync(
            IWin32Window? owner,
            string title,
            Func<IProgress<int>, CancellationToken, Task> work)
        {
            using var dlg = new PrintProgressDialog(title);
            Exception? captured = null;
            var cancelled = false;

            dlg.Shown += async (_, _) =>
            {
                var progress = new Progress<int>(pct =>
                {
                    if (!dlg.IsDisposed)
                    {
                        dlg._progressBar.Value = Math.Max(0, Math.Min(100, pct));
                        dlg._statusLabel.Text = $"اكتمل {pct}%";
                    }
                });

                try
                {
                    await work(progress, dlg._cts.Token);
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    if (!dlg.IsDisposed)
                    {
                        dlg._spinner.Active = false;
                        dlg.Close();
                    }
                }
            };

            dlg.ShowDialog(owner);

            if (captured != null)
            {
                AsyncRunner.LogException(captured);
                UiDialog.ShowError(owner, "فشلت العملية", AsyncRunner.ToArabicErrorMessage(captured));
                return false;
            }

            return !cancelled;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _cts.Dispose();
            base.Dispose(disposing);
        }
    }
}
