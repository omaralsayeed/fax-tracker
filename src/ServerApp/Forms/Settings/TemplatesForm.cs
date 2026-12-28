using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms.Settings
{
    internal sealed class TemplatesForm : FaxForm
    {
        private readonly ServerServices _services;

        public TemplatesForm(ServerServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            Text = "إدارة قوالب الطباعة (Word)";
            ApplyDialogBounds(null, 660, 440);

            var header = new UiSectionHeader
            {
                Title = "قوالب الطباعة والتصدير",
                Subtitle = "تُحفظ القوالب في قاعدة البيانات لضمان توحيد الطباعة على جميع الأجهزة"
            };

            var card = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 14) };
            var stack = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0)
            };

            var faxRow = BuildTemplateRow("قالب الفاكس الكامل (fax.docx)", TemplateType.Fax);
            var presRow = BuildTemplateRow("قالب العرض الشخصي (presentation.docx)", TemplateType.Presentation);
            stack.Controls.Add(faxRow);
            stack.Controls.Add(presRow);

            card.Resize += (_, _) =>
            {
                var width = Math.Max(420, card.ClientSize.Width - card.Padding.Horizontal - 4);
                faxRow.Width = width;
                presRow.Width = width;
            };

            card.Controls.Add(stack);
            Controls.Add(card);
            Controls.Add(header);
        }

        private Panel BuildTemplateRow(string title, TemplateType type)
        {
            var row = new UiCard
            {
                Width = 560,
                Height = 118,
                Padding = new Padding(16, 12, 16, 12),
                Margin = new Padding(0, 0, 0, 12)
            };

            var lbl = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = title,
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };

            var btns = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Padding = new Padding(0, 8, 0, 0),
                BackColor = Color.Transparent
            };

            var openBtn = new UiButton
            {
                Text = "فتح في Word",
                Variant = UiButtonVariant.Outline,
                Width = 122,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, 8, 4)
            };
            openBtn.Click += async (_, _) => await OpenInWordAsync(type);

            var replaceBtn = new UiButton
            {
                Text = "استبدال القالب",
                Variant = UiButtonVariant.Primary,
                Width = 126,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, 8, 4)
            };
            replaceBtn.Click += async (_, _) => await ReplaceAsync(type);

            var resetBtn = new UiButton
            {
                Text = "استعادة الافتراضي",
                Variant = UiButtonVariant.Danger,
                Width = 140,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, 0, 4)
            };
            resetBtn.Click += async (_, _) => await ResetAsync(type);

            btns.Controls.Add(openBtn);
            btns.Controls.Add(replaceBtn);
            btns.Controls.Add(resetBtn);

            row.Controls.Add(btns);
            row.Controls.Add(lbl);
            return row;
        }

        private async Task OpenInWordAsync(TemplateType type)
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                var bytes = await _services.Templates.GetAsync(type, ct);
                var tempPath = Path.Combine(Path.GetTempPath(), $"fax_tpl_{type}_{Guid.NewGuid():N}.docx");
                File.WriteAllBytes(tempPath, bytes);
                Process.Start(new ProcessStartInfo(tempPath) { UseShellExecute = true });
            });
        }

        private async Task ReplaceAsync(TemplateType type)
        {
            using var dlg = new OpenFileDialog
            {
                Filter = "مستندات Word|*.docx",
                Title = "اختيار ملف قالب جديد"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            var bytes = File.ReadAllBytes(dlg.FileName);
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Templates.SaveAsync(type, bytes, ct);
                UiToast.ShowToast(this, "تم حفظ القالب الجديد بنجاح.");
            });
        }

        private async Task ResetAsync(TemplateType type)
        {
            if (!UiConfirmDialog.Show(this, "استعادة القالب الافتراضي", "هل تريد استعادة القالب الافتراضي للنظام؟", danger: true))
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Templates.ResetAsync(type, ct);
                UiToast.ShowToast(this, "تمت استعادة القالب الافتراضي.");
            });
        }
    }
}
