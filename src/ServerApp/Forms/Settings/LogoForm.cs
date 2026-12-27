using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Data;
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

        public LogoForm(ServerServices services)
        {
            _services = services;
            Text = "الشعار وإعدادات التذكير";
            ApplyDialogBounds(null, 540, 480);

            var card = new UiCard { Dock = DockStyle.Fill };
            _preview = new PictureBox
            {
                Dock = DockStyle.Top,
                Height = 200,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = FaxTheme.SurfaceMuted,
                BorderStyle = BorderStyle.FixedSingle
            };

            var uploadBtn = new UiButton
            {
                Text = "رفع شعار جديد (PNG / JPG)",
                Variant = UiButtonVariant.Primary,
                Dock = DockStyle.Top,
                Margin = new Padding(0, 12, 0, 12)
            };
            uploadBtn.Click += async (_, _) => await UploadLogoAsync();

            var reminderLbl = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                Text = "التذكير قبل موعد العرض الشخصي (بالدقائق):"
            };
            _reminderInput = new UiInput { Dock = DockStyle.Top, Text = "30" };

            var saveReminderBtn = new UiButton
            {
                Text = "حفظ مدة التذكير",
                Variant = UiButtonVariant.Outline,
                Dock = DockStyle.Top
            };
            saveReminderBtn.Click += async (_, _) => await SaveReminderAsync();

            card.Controls.Add(saveReminderBtn);
            card.Controls.Add(_reminderInput);
            card.Controls.Add(reminderLbl);
            card.Controls.Add(uploadBtn);
            card.Controls.Add(_preview);
            Controls.Add(card);

            Shown += async (_, _) => await LoadAsync();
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
                var bytes = await _services.Settings.GetAsync(SettingsRepository.LogoKey, ct);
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
                await _services.Settings.SetAsync(SettingsRepository.LogoKey, bytes, ct);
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
