using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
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
        private readonly Label _headerTitle;
        private readonly Label _metaLabel;
        private readonly Label _endorsementsLabel;
        private readonly Label _presentationLabel;
        private readonly UiDataGrid _branchesGrid;
        private readonly ListBox _attachmentsList;
        private FaxDetails? _details;

        public FaxDetailsForm(ServerServices services, int faxId)
        {
            _services = services;
            _faxId = faxId;

            Text = "تفاصيل الفاكس";
            ApplyDialogBounds(null, 920, 760);

            _banner = new UiBanner { Dock = DockStyle.Top };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                BackColor = FaxTheme.Surface,
                Padding = new Padding(FaxTheme.Space2)
            };

            var editBtn = new UiButton { Text = "تعديل", Variant = UiButtonVariant.Primary, Width = 100 };
            editBtn.Click += async (_, _) => await EditAsync();

            var printFaxBtn = new UiButton { Text = "طباعة الفاكس", Variant = UiButtonVariant.Outline, Width = 130 };
            printFaxBtn.Click += async (_, _) => await PrintAsync(TemplateType.Fax);

            var printPresBtn = new UiButton { Text = "طباعة العرض", Variant = UiButtonVariant.Outline, Width = 130 };
            printPresBtn.Click += async (_, _) => await PrintAsync(TemplateType.Presentation);

            var exportBtn = new UiButton { Text = "تصدير Word/PDF", Variant = UiButtonVariant.Outline, Width = 140 };
            exportBtn.Click += async (_, _) => await ExportAsync();

            var closeBtn = new UiButton { Text = "إغلاق", Variant = UiButtonVariant.Ghost, Width = 90 };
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
                RowCount = 3,
                BackColor = FaxTheme.Background
            };
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

            var infoCard = new UiCard { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
            _headerTitle = new Label { Dock = DockStyle.Top, AutoSize = true, Font = FaxTheme.HeadingMd, ForeColor = FaxTheme.Foreground };
            _metaLabel = new Label { Dock = DockStyle.Top, AutoSize = true, Font = FaxTheme.Body, ForeColor = FaxTheme.MutedForeground, Padding = new Padding(0, 4, 0, 4) };
            _endorsementsLabel = new Label { Dock = DockStyle.Top, AutoSize = true, Font = FaxTheme.Body, ForeColor = FaxTheme.Foreground, Padding = new Padding(0, 4, 0, 4) };
            _presentationLabel = new Label { Dock = DockStyle.Top, AutoSize = true, Font = FaxTheme.BodyBold, ForeColor = FaxTheme.Accent, Padding = new Padding(0, 4, 0, 0) };
            infoCard.Controls.Add(_presentationLabel);
            infoCard.Controls.Add(_endorsementsLabel);
            infoCard.Controls.Add(_metaLabel);
            infoCard.Controls.Add(_headerTitle);

            var branchesCard = new UiCard { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };
            _branchesGrid = new UiDataGrid();
            _branchesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Branch", HeaderText = "الفرع" });
            _branchesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Delivered", HeaderText = "حالة التسليم" });
            _branchesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Receiver", HeaderText = "المستلم" });
            _branchesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ReceivedAt", HeaderText = "وقت الاستلام" });
            _branchesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "FirstSeen", HeaderText = "أول مشاهدة" });
            _branchesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LastSeen", HeaderText = "آخر مشاهدة" });
            branchesCard.Controls.Add(_branchesGrid);

            var attCard = new UiCard { Dock = DockStyle.Fill };
            var attBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            var previewBtn = new UiButton { Text = "معاينة المحدد", Variant = UiButtonVariant.Primary, Width = 130 };
            previewBtn.Click += (_, _) => PreviewSelected();
            var downloadOneBtn = new UiButton { Text = "تنزيل المحدد", Variant = UiButtonVariant.Outline, Width = 130 };
            downloadOneBtn.Click += async (_, _) => await DownloadSelectedAsync();
            var downloadAllBtn = new UiButton { Text = "تنزيل الكل", Variant = UiButtonVariant.Outline, Width = 120 };
            downloadAllBtn.Click += async (_, _) => await DownloadAllAsync();
            attBar.Controls.Add(previewBtn);
            attBar.Controls.Add(downloadOneBtn);
            attBar.Controls.Add(downloadAllBtn);

            _attachmentsList = new ListBox
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.Body,
                BackColor = FaxTheme.Surface,
                ForeColor = FaxTheme.Foreground,
                BorderStyle = BorderStyle.FixedSingle,
                RightToLeft = RightToLeft.Yes
            };
            _attachmentsList.DoubleClick += (_, _) => PreviewSelected();
            attCard.Controls.Add(_attachmentsList);
            attCard.Controls.Add(attBar);

            content.Controls.Add(infoCard, 0, 0);
            content.Controls.Add(branchesCard, 0, 1);
            content.Controls.Add(attCard, 0, 2);

            Controls.Add(content);
            Controls.Add(toolbar);
            Controls.Add(_banner);

            Shown += async (_, _) => await LoadAsync();
        }

        public bool Modified { get; private set; }

        private async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                _details = await _services.Faxes.GetAsync(_faxId, ct);
                if (_details == null)
                {
                    _banner.ShowMessage(UiBannerKind.Danger, "الفاكس غير موجود.");
                    return;
                }

                Text = $"تفاصيل الفاكس — {_details.RegistryNo}";
                _headerTitle.Text = $"{_details.RegistryNo}  —  {_details.Subject}";
                _metaLabel.Text = $"جهة الوارد: {_details.SourceName}   |   تاريخ التسجيل: {_details.CreatedAt:yyyy-MM-dd HH:mm}";
                _endorsementsLabel.Text =
                    $"تأشيرة رئيس الشعبة: {_details.HeadEndorsement ?? "—"}   |   تأشيرة النائب: {_details.DeputyEndorsement ?? "—"}";

                _presentationLabel.Text = _details.Presentation == null
                    ? "لا يوجد عرض شخصي"
                    : $"عرض شخصي: {_details.Presentation.Presenter ?? "—"} | الموعد: {_details.Presentation.ScheduledAt:yyyy-MM-dd HH:mm} | الحالة: {(_details.Presentation.PresentedAt.HasValue ? "تم العرض" : "قيد الانتظار")}";

                _branchesGrid.Rows.Clear();
                foreach (var r in _details.Recipients)
                {
                    _branchesGrid.Rows.Add(
                        r.BranchName,
                        r.ReceivedAt.HasValue ? "تم التسليم" : "لم يُسلَّم",
                        r.ReceiverName ?? "—",
                        r.ReceivedAt?.ToString("yyyy-MM-dd HH:mm") ?? "—",
                        r.FirstSeenAt?.ToString("yyyy-MM-dd HH:mm") ?? "لم يُشاهد",
                        r.LastSeenAt?.ToString("yyyy-MM-dd HH:mm") ?? "—");
                }

                _attachmentsList.Items.Clear();
                foreach (var a in _details.Attachments)
                    _attachmentsList.Items.Add($"{a.FileName} ({a.Size / 1024} KB)");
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
