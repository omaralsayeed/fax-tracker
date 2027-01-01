using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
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
        private readonly Panel _attachmentsPanel;
        private readonly List<AttachmentRowControl> _attachmentRows = new List<AttachmentRowControl>();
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

            _attachmentsPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            _attachmentsPanel.Resize += (_, _) => LayoutAttachmentRows();

            attCard.Controls.Add(_attachmentsPanel);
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
                RebuildAttachmentRows();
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

        private void RebuildAttachmentRows()
        {
            _attachmentsPanel.SuspendLayout();
            foreach (var old in _attachmentRows)
            {
                _attachmentsPanel.Controls.Remove(old);
                old.Dispose();
            }
            _attachmentRows.Clear();

            if (_details != null)
            {
                foreach (var att in _details.Attachments)
                {
                    var item = att;
                    var row = new AttachmentRowControl(att, () => PreviewAttachment(item));
                    _attachmentRows.Add(row);
                    _attachmentsPanel.Controls.Add(row);
                }
            }

            _attachmentsPanel.ResumeLayout();
            LayoutAttachmentRows();
        }

        private void LayoutAttachmentRows()
        {
            if (_attachmentsPanel == null)
                return;

            var scroll = _attachmentRows.Count * (AttachmentRowControl.RowHeight + 2) > _attachmentsPanel.ClientSize.Height;
            var rowWidth = Math.Max(200, _attachmentsPanel.ClientSize.Width - (scroll ? SystemInformation.VerticalScrollBarWidth + 2 : 0));
            var y = 0;
            foreach (var row in _attachmentRows)
            {
                row.SetBounds(0, y, rowWidth, AttachmentRowControl.RowHeight);
                y += AttachmentRowControl.RowHeight + 2;
            }
            _attachmentsPanel.AutoScrollMinSize = new Size(0, y);
        }

        private List<AttachmentInfo> GetCheckedAttachments()
        {
            return _attachmentRows
                .Where(r => r.Checked)
                .Select(r => r.Attachment)
                .ToList();
        }

        private void PreviewAttachment(AttachmentInfo att)
        {
            AttachmentViewer.Show(this, att, _services.Attachments.CopyToAsync);
        }

        private void PreviewSelected()
        {
            var checkedItems = GetCheckedAttachments();
            if (checkedItems.Count == 0)
            {
                UiToast.ShowToast(this, "اختر مرفقاً أولاً.");
                return;
            }

            PreviewAttachment(checkedItems[0]);
        }

        private async Task DownloadSelectedAsync()
        {
            var selected = GetCheckedAttachments();
            if (selected.Count == 0)
            {
                UiToast.ShowToast(this, "اختر مرفقاً أولاً.");
                return;
            }

            if (selected.Count == 1)
            {
                var att = selected[0];
                using var dlg = new SaveFileDialog { FileName = att.FileName, Title = "حفظ المرفق" };
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                await AsyncRunner.RunAsync(this, async ct =>
                {
                    using (var fs = File.Create(dlg.FileName))
                    {
                        await _services.Attachments.CopyToAsync(att.Id, fs, ct);
                    }

                    await _services.Api.LogFaxActionAsync(_faxId, AuditAction.Download, new { attachment_id = att.Id, file_name = att.FileName }, ct);

                    UiToast.ShowToast(this, "تم حفظ المرفق بنجاح.");
                });
                return;
            }

            using var folder = new FolderBrowserDialog { Description = "اختر مجلد حفظ المرفقات المحددة" };
            if (folder.ShowDialog(this) != DialogResult.OK)
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                foreach (var att in selected)
                {
                    var target = Path.Combine(folder.SelectedPath, att.FileName);
                    using var fs = File.Create(target);
                    await _services.Attachments.CopyToAsync(att.Id, fs, ct);
                }

                await _services.Api.LogFaxActionAsync(_faxId, AuditAction.Download, new { attachment_ids = selected.Select(a => a.Id).ToArray() }, ct);

                UiToast.ShowToast(this, $"تم تنزيل {selected.Count} مرفق.");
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

                await _services.Api.LogFaxActionAsync(_faxId, AuditAction.Download, new { count = _details.Attachments.Count, all = true }, ct);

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
                await _services.Api.LogFaxActionAsync(_faxId, AuditAction.Print, new { template = type.ToString() }, ct);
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
                await _services.Api.LogFaxActionAsync(_faxId, AuditAction.Export, new { format = format.ToString() }, ct);
            });

            if (ok)
                UiToast.ShowToast(this, "تم تصدير الفاكس بنجاح.");
        }

        private sealed class AttachmentRowControl : Panel
        {
            public const int RowHeight = 42;
            private readonly UiBoldCheckBox _check;

            public AttachmentRowControl(AttachmentInfo attachment, Action onPreview)
            {
                Attachment = attachment;
                Margin = new Padding(0);
                BackColor = Color.Transparent;

                _check = new UiBoldCheckBox
                {
                    Text = $"{attachment.FileName}  —  {Math.Max(1, attachment.Size / 1024)} KB",
                    AccessibleName = $"المرفق — {attachment.FileName}"
                };
                _check.DoubleClick += (_, _) => onPreview?.Invoke();
                Controls.Add(_check);
                Height = RowHeight;
            }

            public AttachmentInfo Attachment { get; }
            public bool Checked => _check.Checked;

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                if (_check == null) return;
                var y = Math.Max(0, (RowHeight - FaxTheme.ControlHeight) / 2);
                _check.SetBounds(0, y, Math.Max(180, ClientSize.Width), FaxTheme.ControlHeight);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using var pen = new Pen(FaxTheme.Border, 1f);
                e.Graphics.DrawLine(pen, 0, Height - 1, ClientSize.Width, Height - 1);
            }
        }
    }
}
