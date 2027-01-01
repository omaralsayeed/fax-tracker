using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Api;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms.Settings
{
    internal sealed class LogoForm : FaxForm
    {
        private readonly ServerServices _services;
        private readonly PictureBox _preview;
        private readonly UiInput _reminderInput;
        private readonly UiCard _card;
        private readonly UiButton _uploadBtn;
        private readonly UiButton _saveReminderBtn;
        private readonly UiField _reminderField;
        private readonly Label _logoCaption;
        private readonly Label _reminderCaption;
        private bool _layingOut;

        public LogoForm(ServerServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            Text = "الشعار وإعدادات التذكير";
            ApplyDialogBounds(null, 620, 620);

            var header = new UiSectionHeader
            {
                Title = "الشعار وإعدادات التذكير",
                Subtitle = "شعار المكتب المطبوع على المستندات ومدة التنبيه قبل موعد العرض الشخصي"
            };

            _card = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(22, 16, 22, 18) };

            _logoCaption = new Label
            {
                AutoSize = false,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = "شعار المكتب",
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };

            _preview = new PictureBox
            {
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = FaxTheme.SurfaceMuted,
                BorderStyle = BorderStyle.FixedSingle
            };

            _uploadBtn = new UiButton
            {
                Text = "رفع شعار جديد (PNG / JPG)",
                Variant = UiButtonVariant.Primary,
                Height = FaxTheme.ControlHeight
            };
            _uploadBtn.Click += async (_, _) => await UploadLogoAsync();

            _reminderCaption = new Label
            {
                AutoSize = false,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = "تذكير العرض الشخصي",
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };

            _reminderInput = new UiInput { Text = "30", AccessibleName = "مدة التذكير بالدقائق" };
            _reminderField = new UiField("التذكير قبل موعد العرض الشخصي (بالدقائق)", _reminderInput);

            _saveReminderBtn = new UiButton
            {
                Text = "حفظ مدة التذكير",
                Variant = UiButtonVariant.Outline,
                Width = 150,
                Height = FaxTheme.ControlHeight
            };
            _saveReminderBtn.Click += async (_, _) => await SaveReminderAsync();

            _card.Controls.Add(_saveReminderBtn);
            _card.Controls.Add(_reminderField);
            _card.Controls.Add(_reminderCaption);
            _card.Controls.Add(_uploadBtn);
            _card.Controls.Add(_preview);
            _card.Controls.Add(_logoCaption);

            Controls.Add(_card);
            Controls.Add(header);

            _card.Layout += (_, _) => LayoutCard();
            _card.Resize += (_, _) => LayoutCard();
            LayoutCard();

            Shown += async (_, _) => await LoadAsync();
        }

        private void LayoutCard()
        {
            if (_layingOut || _card == null || _preview == null)
                return;

            _layingOut = true;
            try
            {
                var pad = _card.Padding;
                var width = Math.Max(200, _card.ClientSize.Width - pad.Horizontal);
                var x = pad.Left;
                var y = pad.Top;

                _logoCaption.SetBounds(x, y, width, 24);
                y += 26;
                var previewHeight = Math.Min(210, Math.Max(120, _card.ClientSize.Height / 2 - 20));
                _preview.SetBounds(x, y, width, previewHeight);
                y += previewHeight + 10;
                _uploadBtn.SetBounds(x, y, 200, FaxTheme.ControlHeight);
                y += FaxTheme.ControlHeight + 18;

                using (var pen = new Pen(FaxTheme.Border, 1f))
                {
                    // Separator is painted on the card itself; layout reserves vertical space.
                }

                _reminderCaption.SetBounds(x, y, width, 24);
                y += 28;
                _reminderField.SetBounds(x, y, 260, _reminderField.Height);
                y += _reminderField.Height + 8;
                _saveReminderBtn.Location = new Point(x, y);
            }
            finally
            {
                _layingOut = false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _preview.Image?.Dispose();
            base.Dispose(disposing);
        }

        private async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                var bytes = await _services.Settings.GetAsync(FaxTrackerApiClient.LogoKey, ct);
                if (bytes != null && bytes.Length > 0)
                {
                    using var ms = new MemoryStream(bytes);
                    _preview.Image?.Dispose();
                    _preview.Image = Image.FromStream(ms);
                }

                var minutes = await _services.Settings.GetReminderMinutesAsync(ct);
                _reminderInput.Text = minutes.ToString();
            });
        }

        private async Task UploadLogoAsync()
        {
            using var dlg = new OpenFileDialog
            {
                Filter = "ملفات الصور|*.png;*.jpg;*.jpeg;*.bmp",
                Title = "اختيار الشعار"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            var bytes = File.ReadAllBytes(dlg.FileName);
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Settings.SetAsync(FaxTrackerApiClient.LogoKey, bytes, ct);
                using var ms = new MemoryStream(bytes);
                _preview.Image?.Dispose();
                _preview.Image = Image.FromStream(ms);
                UiToast.ShowToast(this, "تم حفظ الشعار بنجاح.");
            });
        }

        private async Task SaveReminderAsync()
        {
            if (!int.TryParse(_reminderInput.Text.Trim(), out var minutes))
            {
                _reminderInput.SetError("أدخل رقماً صحيحاً.");
                return;
            }
            _reminderInput.SetError(null);

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Settings.SetReminderMinutesAsync(minutes, ct);
                UiToast.ShowToast(this, "تم حفظ مدة التذكير.");
            });
        }
    }
}
