using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
using FaxTracker.Core.Services;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class FaxDetailsForm : FaxForm
    {
        private readonly ServerServices _services;
        private readonly int _faxId;
        private readonly UiBanner _banner;
        private readonly UiCard _infoCard;
        private readonly List<Label> _infoLabels = new List<Label>();
        private RowStyle? _infoRow;
        private readonly Label _attachmentsTitle;
        private readonly UiListBox _attachmentsList;
        private FaxDetails? _details;
        private bool _layingOutInfo;

        public FaxDetailsForm(ServerServices services, int faxId)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _faxId = faxId;

            Text = "تفاصيل الفاكس";
            ApplyDialogBounds(null, 940, 780);

            _banner = new UiBanner { Dock = DockStyle.Top };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, FaxTheme.Space3)
            };

            var editBtn = new UiButton
            {
                Text = "تعديل",
                Variant = UiButtonVariant.Primary,
                Width = 96,
                Margin = new Padding(0, 0, FaxTheme.Space2, FaxTheme.Space1)
            };
            editBtn.Click += async (_, _) => await EditAsync();

            var printFaxBtn = new UiButton
            {
                Text = "طباعة الفاكس",
                Variant = UiButtonVariant.Outline,
                Width = 126,
                Margin = new Padding(0, 0, FaxTheme.Space2, FaxTheme.Space1)
            };
            printFaxBtn.Click += async (_, _) => await PrintAsync(TemplateType.Fax);

            var printPresBtn = new UiButton
            {
                Text = "طباعة العرض",
                Variant = UiButtonVariant.Outline,
                Width = 126,
                Margin = new Padding(0, 0, FaxTheme.Space2, FaxTheme.Space1)
            };
            printPresBtn.Click += async (_, _) => await PrintAsync(TemplateType.Presentation);

            var exportBtn = new UiButton
            {
                Text = "تصدير Word/PDF",
                Variant = UiButtonVariant.Outline,
                Width = 136,
                Margin = new Padding(0, 0, FaxTheme.Space2, FaxTheme.Space1)
            };
            exportBtn.Click += async (_, _) => await ExportAsync();

            var closeBtn = new UiButton
            {
                Text = "إغلاق",
                Variant = UiButtonVariant.Ghost,
                Width = 86,
                Margin = new Padding(0, 0, 0, FaxTheme.Space1)
            };
            closeBtn.Click += (_, _) => Close();

            toolbar.Controls.Add(editBtn);
            toolbar.Controls.Add(printFaxBtn);
            toolbar.Controls.Add(printPresBtn);
            toolbar.Controls.Add(exportBtn);
            toolbar.Controls.Add(closeBtn);

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = FaxTheme.Background,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 178));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _infoRow = content.RowStyles[0];

            _infoCard = new UiCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, FaxTheme.Space2),
                Padding = new Padding(18, 12, 18, 12)
            };
            _infoCard.Resize += (_, _) => LayoutInfoCard();
            _infoCard.Layout += (_, _) => LayoutInfoCard();
            SetInfoLines(new[] { ("جارٍ تحميل بيانات الفاكس...", true) });

            var attCard = new UiCard
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 10, 12, 10)
            };
            _attachmentsTitle = MakeCardCaption("المرفقات");

            var attBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 42,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 2, 0, 2)
            };
            var previewBtn = new UiButton
            {
                Text = "معاينة المحدد",
                Variant = UiButtonVariant.Primary,
                Width = 122,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, FaxTheme.Space2, 0)
            };
            previewBtn.Click += (_, _) => PreviewSelected();
            var downloadOneBtn = new UiButton
            {
                Text = "تنزيل المحدد",
                Variant = UiButtonVariant.Outline,
                Width = 122,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, FaxTheme.Space2, 0)
            };
            downloadOneBtn.Click += async (_, _) => await DownloadSelectedAsync();
            var downloadAllBtn = new UiButton
            {
                Text = "تنزيل الكل",
                Variant = UiButtonVariant.Outline,
                Width = 112,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, 0, 0)
            };
            downloadAllBtn.Click += async (_, _) => await DownloadAllAsync();
            attBar.Controls.Add(previewBtn);
            attBar.Controls.Add(downloadOneBtn);
            attBar.Controls.Add(downloadAllBtn);

            _attachmentsList = new UiListBox { Dock = DockStyle.Fill, Margin = new Padding(0) };
            _attachmentsList.DoubleClick += (_, _) => PreviewSelected();

            attCard.Controls.Add(_attachmentsList);
            attCard.Controls.Add(attBar);
            attCard.Controls.Add(_attachmentsTitle);

            content.Controls.Add(_infoCard, 0, 0);
            content.Controls.Add(attCard, 0, 1);

            Controls.Add(content);
            Controls.Add(toolbar);
            Controls.Add(_banner);

            Shown += async (_, _) => await LoadAsync();
        }

        public bool Modified { get; private set; }

        private static Label MakeInfoLabel(Font font, Color color)
        {
            return new Label
            {
                AutoSize = false,
                Font = font,
                ForeColor = color,
                BackColor = Color.Transparent,
                // Mirrored RTL layout flips alignment, so Left shows at the right side.
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };
        }

        private static Label MakeCardCaption(string text)
        {
            return new Label
            {
                Dock = DockStyle.Top,
                Height = 26,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = text,
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };
        }

        private void SetInfoLines(IEnumerable<(string Text, bool Heading)> rows)
        {
            if (_infoCard == null)
                return;

            _infoCard.SuspendLayout();
            try
            {
                foreach (var old in _infoLabels)
                {
                    _infoCard.Controls.Remove(old);
                    old.Dispose();
                }
                _infoLabels.Clear();

                foreach (var row in rows)
                {
                    var label = MakeInfoLabel(row.Heading ? FaxTheme.HeadingSm : FaxTheme.Body, FaxTheme.Foreground);
                    label.Text = row.Text;
                    _infoCard.Controls.Add(label);
                    _infoLabels.Add(label);
                }
            }
            finally
            {
                _infoCard.ResumeLayout();
            }

            LayoutInfoCard();
        }

        private void LayoutInfoCard()
        {
            if (_layingOutInfo || _infoCard == null)
                return;

            _layingOutInfo = true;
            try
            {
                var pad = _infoCard.Padding;
                var width = Math.Max(120, _infoCard.ClientSize.Width - pad.Horizontal);
                var x = pad.Left;
                var y = pad.Top;

                var flags = TextFormatFlags.WordBreak | TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix;
                foreach (var label in _infoLabels)
                {
                    if (string.IsNullOrWhiteSpace(label.Text))
                    {
                        label.SetBounds(x, y, width, 0);
                        continue;
                    }

                    var height = Math.Max(24, TextRenderer.MeasureText(label.Text, label.Font, new Size(width, 0), flags).Height);
                    label.SetBounds(x, y, width, height);
                    y += height + 4;
                }

                var needed = y - 4 + pad.Bottom;
                if (_infoRow != null && _infoCard.ClientSize.Width > 0 && Math.Abs(_infoRow.Height - needed) > 0.5f)
                    _infoRow.Height = needed;
            }
            finally
            {
                _layingOutInfo = false;
            }
        }

        private async Task LoadAsync()
        {
            _banner.Clear();
            await AsyncRunner.RunAsync(this, async ct =>
            {
                _details = await _services.Faxes.GetAsync(_faxId, ct);
                if (_details == null)
                {
                    _banner.ShowMessage(UiBannerKind.Danger, "الفاكس غير موجود أو تم حذفه.");
                    SetInfoLines(new[] { ("الفاكس غير متوفر", true) });
                    return;
                }

                Text = $"تفاصيل الفاكس — {_details.RegistryNo}";
                SetInfoLines(FaxInfoLines.Build(_details));

                _attachmentsTitle.Text = $"المرفقات ({_details.Attachments.Count})";
                _attachmentsList.Items.Clear();
                foreach (var a in _details.Attachments)
                    _attachmentsList.Items.Add($"{a.FileName}  —  {Math.Max(1, a.Size / 1024)} KB");
            });
        }

        private async Task EditAsync()
        {
            using var form = new FaxEditForm(_services, _faxId);
            if (form.ShowDialog(this) == DialogResult.OK)
            {
                Modified = true;
                await LoadAsync();
            }
        }

        private void PreviewSelected()
        {
            if (_details == null || _attachmentsList.SelectedIndex < 0 || _attachmentsList.SelectedIndex >= _details.Attachments.Count)
                return;

            var att = _details.Attachments[_attachmentsList.SelectedIndex];
            AttachmentViewer.Show(this, att, _services.Attachments.CopyToAsync);
        }

        private async Task DownloadSelectedAsync()
        {
            if (_details == null || _attachmentsList.SelectedIndex < 0 || _attachmentsList.SelectedIndex >= _details.Attachments.Count)
                return;

            var att = _details.Attachments[_attachmentsList.SelectedIndex];
            using var dlg = new SaveFileDialog { FileName = att.FileName, Title = "حفظ المرفق" };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                using (var fs = File.Create(dlg.FileName))
                {
                    await _services.Attachments.CopyToAsync(att.Id, fs, ct);
                }

                using (var conn = await _services.Db.OpenAsync(ct))
                using (var tx = await conn.BeginTransactionAsync(ct))
                {
                    await _services.Audit.WriteAsync(tx, AuditAction.Download, "fax", _faxId, new { attachment_id = att.Id, file_name = att.FileName }, null, ct);
                    await tx.CommitAsync(ct);
                }

                UiToast.ShowToast(this, "تم حفظ المرفق بنجاح.");
            });
        }

        private async Task DownloadAllAsync()
        {
            if (_details == null || _details.Attachments.Count == 0)
                return;

            using var dlg = new FolderBrowserDialog { Description = "اختر مجلد حفظ جميع المرفقات" };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                foreach (var att in _details.Attachments)
                {
                    var target = Path.Combine(dlg.SelectedPath, att.FileName);
                    using var fs = File.Create(target);
                    await _services.Attachments.CopyToAsync(att.Id, fs, ct);
                }

                using (var conn = await _services.Db.OpenAsync(ct))
                using (var tx = await conn.BeginTransactionAsync(ct))
                {
                    await _services.Audit.WriteAsync(tx, AuditAction.Download, "fax", _faxId, new { count = _details.Attachments.Count, all = true }, null, ct);
                    await tx.CommitAsync(ct);
                }

                UiToast.ShowToast(this, $"تم تنزيل {_details.Attachments.Count} مرفق.");
            });
        }

        private async Task PrintAsync(TemplateType type)
        {
            if (_details == null) return;
            if (type == TemplateType.Presentation && !_details.HasPresentation)
            {
                UiDialog.ShowWarning(this, "لا يوجد عرض شخصي", "هذا الفاكس لا يحتوي على عرض شخصي.");
                return;
            }

            using var printDlg = new PrintDialog { UseEXDialog = true };
            if (printDlg.ShowDialog(this) != DialogResult.OK)
                return;

            var ok = await PrintProgressDialog.RunAsync(this, "جارٍ الطباعة...", async (progress, ct) =>
            {
                await _services.Print.PrintAsync(new[] { _details }, type, printDlg.PrinterSettings.PrinterName, progress, ct);
                using var conn = await _services.Db.OpenAsync(ct);
                using var tx = await conn.BeginTransactionAsync(ct);
                await _services.Audit.WriteAsync(tx, AuditAction.Print, "fax", _faxId, new { template = type.ToString() }, null, ct);
                await tx.CommitAsync(ct);
            });

            if (ok)
                UiToast.ShowToast(this, "تم إرسال المستند للطباعة.");
        }

        private async Task ExportAsync()
        {
            if (_details == null) return;

            using var dlg = new SaveFileDialog
            {
                FileName = $"{_details.RegistryNo}.pdf",
                Filter = "ملف PDF|*.pdf|مستند Word|*.docx",
                Title = "تصدير الفاكس"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            var format = string.Equals(Path.GetExtension(dlg.FileName), ".docx", StringComparison.OrdinalIgnoreCase)
                ? ExportFormat.Word
                : ExportFormat.Pdf;

            var ok = await PrintProgressDialog.RunAsync(this, "جارٍ التصدير...", async (progress, ct) =>
            {
                await _services.Print.ExportAsync(new[] { _details }, TemplateType.Fax, format, dlg.FileName, progress, ct);
                using var conn = await _services.Db.OpenAsync(ct);
                using var tx = await conn.BeginTransactionAsync(ct);
                await _services.Audit.WriteAsync(tx, AuditAction.Export, "fax", _faxId, new { format = format.ToString() }, null, ct);
                await tx.CommitAsync(ct);
            });

            if (ok)
                UiToast.ShowToast(this, "تم تصدير الفاكس بنجاح.");
        }
    }
}
