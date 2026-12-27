using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Services;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class FaxEditForm : FaxForm
    {
        private readonly ServerServices _services;
        private readonly int? _faxId;
        private readonly UiBanner _banner;
        private readonly UiInput _subjectInput;
        private readonly UiComboBox _sourceCombo;
        private readonly UiInput _registryInput;
        private readonly UiInput _headEndorsementInput;
        private readonly UiInput _deputyEndorsementInput;
        private readonly FlowLayoutPanel _branchesPanel;
        private readonly UiSwitch _hasPresentationSwitch;
        private readonly Panel _presentationPanel;
        private readonly UiInput _presenterInput;
        private readonly DateTimePicker _scheduledAtPicker;
        private readonly UiInput _notesInput;
        private readonly ListBox _attachmentsList;
        private readonly UiButton _saveButton;

        private readonly List<Source> _sources = new List<Source>();
        private readonly List<BranchRowControl> _branchControls = new List<BranchRowControl>();
        private readonly List<PreparedFile> _addedFiles = new List<PreparedFile>();
        private readonly List<AttachmentInfo> _existingAttachments = new List<AttachmentInfo>();
        private readonly List<int> _removedAttachmentIds = new List<int>();

        public FaxEditForm(ServerServices services, int? faxId = null)
        {
            _services = services;
            _faxId = faxId;

            Text = _faxId.HasValue ? "تعديل فاكس" : "تسجيل فاكس جديد";
            ApplyDialogBounds(null, 860, 740);

            _banner = new UiBanner { Dock = DockStyle.Top };

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = FaxTheme.Background };
            var stack = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(FaxTheme.Space3)
            };

            var basicCard = new UiCard { Width = 780, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            var basicFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };

            _registryInput = new UiInput { Width = 320, ReadOnly = true, Text = _faxId.HasValue ? string.Empty : "تلقائي عند الحفظ" };
            _subjectInput = new UiInput { Width = 720, MaxLength = FaxValidator.MaxSubjectLength, AccessibleName = "موضوع الفاكس" };
            _sourceCombo = new UiComboBox { Width = 360, AccessibleName = "جهة الوارد" };
            _headEndorsementInput = new UiInput { Width = 720, Multiline = true, Height = 72, AccessibleName = "تأشيرة رئيس الشعبة" };
            _deputyEndorsementInput = new UiInput { Width = 720, Multiline = true, Height = 72, AccessibleName = "تأشيرة نائب رئيس الشعبة" };

            basicFlow.Controls.Add(MakeField("رقم القيد", _registryInput));
            basicFlow.Controls.Add(MakeField("موضوع الفاكس *", _subjectInput));
            basicFlow.Controls.Add(MakeField("جهة الوارد *", _sourceCombo));
            basicFlow.Controls.Add(MakeField("تأشيرة رئيس الشعبة", _headEndorsementInput));
            basicFlow.Controls.Add(MakeField("تأشيرة نائب رئيس الشعبة", _deputyEndorsementInput));
            basicCard.Controls.Add(basicFlow);

            var branchesCard = new UiCard { Width = 780, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            var branchesHeader = new Label
            {
                Dock = DockStyle.Top,
                Height = 26,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                Text = "الأفرع المعنية * (مع إمكانية تحديد المستلم اختيارياً)"
            };
            _branchesPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(0, 8, 0, 0)
            };
            branchesCard.Controls.Add(_branchesPanel);
            branchesCard.Controls.Add(branchesHeader);

            var presCard = new UiCard { Width = 780, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            _hasPresentationSwitch = new UiSwitch { Dock = DockStyle.Top, Text = "له عرض شخصي؟" };
            _presentationPanel = new Panel { Dock = DockStyle.Top, AutoSize = true, Visible = false, Padding = new Padding(0, 8, 0, 0) };
            var presFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            _presenterInput = new UiInput { Width = 360, AccessibleName = "القائم بالعرض" };
            _scheduledAtPicker = new DateTimePicker
            {
                Width = 260,
                RightToLeft = RightToLeft.Yes,
                RightToLeftLayout = true,
                Font = FaxTheme.Body,
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "yyyy-MM-dd HH:mm",
                Value = DateTime.Now.AddHours(1)
            };
            _notesInput = new UiInput { Width = 720, Multiline = true, Height = 72, AccessibleName = "ملاحظات العرض" };
            presFlow.Controls.Add(MakeField("القائم بالعرض", _presenterInput));
            presFlow.Controls.Add(MakeField("تاريخ ووقت العرض *", _scheduledAtPicker));
            presFlow.Controls.Add(MakeField("ملاحظات", _notesInput));
            _presentationPanel.Controls.Add(presFlow);
            _hasPresentationSwitch.CheckedChanged += (_, _) => _presentationPanel.Visible = _hasPresentationSwitch.Checked;
            presCard.Controls.Add(_presentationPanel);
            presCard.Controls.Add(_hasPresentationSwitch);

            var attCard = new UiCard { Width = 780, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            var attToolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            var addFilesBtn = new UiButton { Text = "إرفاق ملفات (صور / PDF)", Variant = UiButtonVariant.Outline, Width = 190 };
            addFilesBtn.Click += (_, _) => PickAttachments();
            var removeFileBtn = new UiButton { Text = "إزالة المرفق المحدد", Variant = UiButtonVariant.Danger, Width = 150 };
            removeFileBtn.Click += (_, _) => RemoveSelectedAttachment();
            attToolbar.Controls.Add(addFilesBtn);
            attToolbar.Controls.Add(removeFileBtn);

            _attachmentsList = new ListBox
            {
                Dock = DockStyle.Top,
                Height = 110,
                Font = FaxTheme.Body,
                BackColor = FaxTheme.Surface,
                ForeColor = FaxTheme.Foreground,
                BorderStyle = BorderStyle.FixedSingle,
                RightToLeft = RightToLeft.Yes
            };
            attCard.Controls.Add(_attachmentsList);
            attCard.Controls.Add(attToolbar);

            stack.Controls.Add(basicCard);
            stack.Controls.Add(branchesCard);
            stack.Controls.Add(presCard);
            stack.Controls.Add(attCard);
            scroll.Controls.Add(stack);

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = FaxTheme.Surface,
                Padding = new Padding(FaxTheme.Space3, FaxTheme.Space2, FaxTheme.Space3, FaxTheme.Space2)
            };

            _saveButton = new UiButton
            {
                Text = _faxId.HasValue ? "حفظ التعديلات" : "حفظ الفاكس",
                LoadingText = "جارٍ الحفظ...",
                Variant = UiButtonVariant.Primary,
                Width = 150
            };
            _saveButton.Click += async (_, _) => await SaveAsync();

            var cancelBtn = new UiButton
            {
                Text = "إلغاء",
                Variant = UiButtonVariant.Outline,
                DialogResult = DialogResult.Cancel,
                Width = 100
            };
            cancelBtn.Click += (_, _) => Close();

            footer.Controls.Add(_saveButton);
            footer.Controls.Add(cancelBtn);
            CancelButton = cancelBtn;

            Controls.Add(scroll);
            Controls.Add(footer);
            Controls.Add(_banner);

            Shown += async (_, _) => await LoadFormDataAsync();
        }

        private async Task LoadFormDataAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                var sources = await _services.Sources.ListAsync(ct);
                _sources.Clear();
                _sources.AddRange(sources);
                _sourceCombo.Items.Clear();
                foreach (var s in _sources)
                    _sourceCombo.Items.Add(s.Name);
                if (_sources.Count > 0)
                    _sourceCombo.SelectedIndex = 0;

                var branches = await _services.Branches.ListAsync(includeInactive: false, ct);
                _branchesPanel.Controls.Clear();
                _branchControls.Clear();

                foreach (var branch in branches)
                {
                    var soldiers = await _services.Soldiers.ListActiveAsync(branch.Id, ct);
                    var ctrl = new BranchRowControl(branch, soldiers);
                    _branchControls.Add(ctrl);
                    _branchesPanel.Controls.Add(ctrl);
                }

                if (_faxId.HasValue)
                {
                    var details = await _services.Faxes.GetAsync(_faxId.Value, ct);
                    if (details == null)
                    {
                        _banner.ShowMessage(UiBannerKind.Danger, "الفاكس غير موجود.");
                        _saveButton.Enabled = false;
                        return;
                    }

                    _registryInput.Text = details.RegistryNo;
                    _subjectInput.Text = details.Subject;
                    _headEndorsementInput.Text = details.HeadEndorsement ?? string.Empty;
                    _deputyEndorsementInput.Text = details.DeputyEndorsement ?? string.Empty;

                    var srcIdx = _sources.FindIndex(s => s.Id == details.SourceId);
                    if (srcIdx >= 0)
                        _sourceCombo.SelectedIndex = srcIdx;

                    foreach (var rec in details.Recipients)
                    {
                        var ctrl = _branchControls.FirstOrDefault(b => b.Branch.Id == rec.BranchId);
                        ctrl?.SetExisting(rec);
                    }

                    if (details.Presentation != null)
                    {
                        _hasPresentationSwitch.Checked = true;
                        _presenterInput.Text = details.Presentation.Presenter ?? string.Empty;
                        _scheduledAtPicker.Value = details.Presentation.ScheduledAt;
                        _notesInput.Text = details.Presentation.Notes ?? string.Empty;
                    }

                    _existingAttachments.AddRange(details.Attachments);
                    RefreshAttachmentsList();
                }
            });
        }

        private void PickAttachments()
        {
            using var dlg = new OpenFileDialog
            {
                Multiselect = true,
                Filter = "الصور وملفات PDF|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.pdf",
                Title = "اختيار المرفقات"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            _banner.Clear();
            foreach (var file in dlg.FileNames)
            {
                try
                {
                    var prepared = AttachmentProcessor.PrepareFiles(file);
                    _addedFiles.AddRange(prepared);
                }
                catch (Exception ex)
                {
                    _banner.ShowMessage(UiBannerKind.Danger, $"{Path.GetFileName(file)}: {ex.Message}");
                }
            }

            RefreshAttachmentsList();
        }

        private void RemoveSelectedAttachment()
        {
            var idx = _attachmentsList.SelectedIndex;
            if (idx < 0)
                return;

            if (idx < _existingAttachments.Count)
            {
                _removedAttachmentIds.Add(_existingAttachments[idx].Id);
                _existingAttachments.RemoveAt(idx);
            }
            else
            {
                var addedIdx = idx - _existingAttachments.Count;
                if (addedIdx >= 0 && addedIdx < _addedFiles.Count)
                    _addedFiles.RemoveAt(addedIdx);
            }

            RefreshAttachmentsList();
        }

        private void RefreshAttachmentsList()
        {
            _attachmentsList.Items.Clear();
            foreach (var a in _existingAttachments)
                _attachmentsList.Items.Add($"[محفوظ] {a.FileName} ({a.Size / 1024} KB)");
            foreach (var f in _addedFiles)
                _attachmentsList.Items.Add($"[جديد] {f.Name} ({f.Data.Length / 1024} KB)");
        }

        private async Task SaveAsync()
        {
            _banner.Clear();
            _subjectInput.SetError(null);

            var sourceId = _sourceCombo.SelectedIndex >= 0 && _sourceCombo.SelectedIndex < _sources.Count
                ? _sources[_sourceCombo.SelectedIndex].Id
                : 0;

            var recipients = _branchControls
                .Where(c => c.IsChecked)
                .Select(c => c.ToInput())
                .ToList();

            var presentation = _hasPresentationSwitch.Checked
                ? new Presentation(_presenterInput.Text, _scheduledAtPicker.Value, _notesInput.Text, null)
                : null;

            var input = new FaxInput(
                _subjectInput.Text,
                sourceId,
                _headEndorsementInput.Text,
                _deputyEndorsementInput.Text,
                recipients,
                presentation);

            var errors = FaxValidator.Validate(input);
            if (errors.Count > 0)
            {
                if (string.IsNullOrWhiteSpace(_subjectInput.Text))
                    _subjectInput.SetError("موضوع الفاكس مطلوب.");
                _banner.ShowMessage(UiBannerKind.Danger, string.Join(" — ", errors));
                return;
            }

            _saveButton.IsLoading = true;
            try
            {
                await AsyncRunner.RunAsync(this, async ct =>
                {
                    if (_faxId.HasValue)
                    {
                        await _services.Faxes.UpdateAsync(_faxId.Value, input, _addedFiles, _removedAttachmentIds, ct);
                    }
                    else
                    {
                        await _services.Faxes.CreateAsync(input, _addedFiles, ct);
                    }

                    DialogResult = DialogResult.OK;
                    Close();
                });
            }
            finally
            {
                if (!IsDisposed)
                    _saveButton.IsLoading = false;
            }
        }

        private static Panel MakeField(string label, Control control)
        {
            var panel = new Panel { AutoSize = true, Margin = new Padding(0, 0, 0, 8), BackColor = Color.Transparent };
            var lbl = new Label
            {
                Dock = DockStyle.Top,
                Height = 20,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                Text = label
            };
            control.Dock = DockStyle.Top;
            panel.Controls.Add(control);
            panel.Controls.Add(lbl);
            return panel;
        }

        private sealed class BranchRowControl : FlowLayoutPanel
        {
            private readonly UiCheckBox _check;
            private readonly UiComboBox _soldierCombo;
            private readonly DateTimePicker _receivedPicker;
            private readonly IReadOnlyList<Soldier> _soldiers;
            private bool _lockedExisting;

            public BranchRowControl(Branch branch, IReadOnlyList<Soldier> soldiers)
            {
                Branch = branch;
                _soldiers = soldiers;
                AutoSize = true;
                WrapContents = true;
                Margin = new Padding(0, 2, 0, 4);
                BackColor = Color.Transparent;

                _check = new UiCheckBox { Text = branch.Name, Width = 170, Margin = new Padding(4, 8, 4, 4) };
                _soldierCombo = new UiComboBox { Width = 200, Enabled = false, Margin = new Padding(4) };
                _soldierCombo.Items.Add("— بدون تحديد مستلم —");
                foreach (var s in soldiers)
                    _soldierCombo.Items.Add(s.Name);
                _soldierCombo.SelectedIndex = 0;

                _receivedPicker = new DateTimePicker
                {
                    Width = 170,
                    Enabled = false,
                    RightToLeft = RightToLeft.Yes,
                    RightToLeftLayout = true,
                    Font = FaxTheme.Caption,
                    Format = DateTimePickerFormat.Custom,
                    CustomFormat = "yyyy-MM-dd HH:mm",
                    Value = DateTime.Now,
                    Margin = new Padding(4, 6, 4, 4)
                };

                _check.CheckedChanged += (_, _) =>
                {
                    var active = _check.Checked && !_lockedExisting;
                    _soldierCombo.Enabled = active;
                    _receivedPicker.Enabled = active;
                };

                Controls.Add(_check);
                Controls.Add(_soldierCombo);
                Controls.Add(_receivedPicker);
            }

            public Branch Branch { get; }
            public bool IsChecked => _check.Checked;

            public void SetExisting(FaxRecipientInfo info)
            {
                _lockedExisting = true;
                _check.Checked = true;
                _soldierCombo.Enabled = false;
                _receivedPicker.Enabled = false;
                if (info.ReceivedAt.HasValue)
                    _receivedPicker.Value = info.ReceivedAt.Value;
            }

            public RecipientInput ToInput()
            {
                if (_lockedExisting)
                    return new RecipientInput(Branch.Id, null, null);

                int? soldierId = null;
                DateTime? receivedAt = null;
                if (_soldierCombo.SelectedIndex > 0 && _soldierCombo.SelectedIndex - 1 < _soldiers.Count)
                {
                    soldierId = _soldiers[_soldierCombo.SelectedIndex - 1].Id;
                    receivedAt = _receivedPicker.Value;
                }

                return new RecipientInput(Branch.Id, soldierId, receivedAt);
            }
        }
    }
}
