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
        private const int CardPadX = 18;
        private const int CardPadTop = 14;
        private const int CardPadBottom = 16;
        private const int TitleHeight = 26;
        private const int TitleGap = 8;
        private const int FieldGap = 10;

        private readonly ServerServices _services;
        private readonly int? _faxId;
        private readonly UiBanner _banner;
        private readonly UiInput _subjectInput;
        private readonly UiComboBox _sourceCombo;
        private readonly UiInput _registryInput;
        private readonly UiInput _headEndorsementInput;
        private readonly UiInput _deputyEndorsementInput;
        private readonly Panel _branchesPanel;
        private readonly UiCard _basicCard;
        private readonly UiCard _branchesCard;
        private readonly UiCard _presCard;
        private readonly UiCard _attCard;
        private readonly UiSwitch _hasPresentationSwitch;
        private readonly Panel _presentationPanel;
        private readonly UiInput _presenterInput;
        private readonly UiDateTimePicker _scheduledAtPicker;
        private readonly UiInput _notesInput;
        private readonly UiListBox _attachmentsList;
        private readonly UiButton _saveButton;
        private readonly UiButton _addFilesButton;
        private readonly UiButton _removeFileButton;
        private readonly UiButton _cancelButton;
        private readonly Label _attCaption;
        private readonly Panel _scroll;
        private readonly Panel _stack;
        private readonly Panel _footer;
        private readonly Label _basicTitle;
        private readonly Label _branchesTitle;
        private readonly UiField _registryField;
        private readonly UiField _subjectField;
        private readonly UiField _sourceField;
        private readonly UiField _headField;
        private readonly UiField _deputyField;
        private readonly UiField _presenterField;
        private readonly UiField _scheduledField;
        private readonly UiField _notesField;
        private bool _syncingLayout;

        private readonly List<Source> _sources = new List<Source>();
        private readonly List<BranchRowControl> _branchControls = new List<BranchRowControl>();
        private readonly List<PreparedFile> _addedFiles = new List<PreparedFile>();
        private readonly List<AttachmentInfo> _existingAttachments = new List<AttachmentInfo>();
        private readonly List<int> _removedAttachmentIds = new List<int>();

        public FaxEditForm(ServerServices services, int? faxId = null)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _faxId = faxId;

            Text = _faxId.HasValue ? "تعديل فاكس" : "تسجيل فاكس جديد";
            Padding = new Padding(0);
            ApplyDialogBounds(null, 900, 780);

            _banner = new UiBanner { Dock = DockStyle.Top };

            _scroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = FaxTheme.Background
            };
            _stack = new Panel
            {
                Location = new Point(0, 0),
                BackColor = FaxTheme.Background
            };

            // Basic fields
            _registryInput = new UiInput { ReadOnly = true, Text = _faxId.HasValue ? string.Empty : "تلقائي عند الحفظ" };
            _subjectInput = new UiInput { MaxLength = FaxValidator.MaxSubjectLength, AccessibleName = "موضوع الفاكس" };
            _sourceCombo = new UiComboBox { AccessibleName = "جهة الوارد" };
            _headEndorsementInput = new UiInput { Multiline = true, Height = 92, AccessibleName = "تأشيرة رئيس الشعبة" };
            _deputyEndorsementInput = new UiInput { Multiline = true, Height = 92, AccessibleName = "تأشيرة نائب رئيس الشعبة" };

            _registryField = new UiField("رقم القيد", _registryInput);
            _subjectField = new UiField("موضوع الفاكس *", _subjectInput);
            _sourceField = new UiField("جهة الوارد *", _sourceCombo);
            _headField = new UiField("تأشيرة رئيس الشعبة", _headEndorsementInput);
            _deputyField = new UiField("تأشيرة نائب رئيس الشعبة", _deputyEndorsementInput);

            _basicTitle = MakeCardTitle("البيانات الأساسية");
            _basicCard = new UiCard();
            _basicCard.Controls.Add(_basicTitle);
            _basicCard.Controls.Add(_registryField);
            _basicCard.Controls.Add(_subjectField);
            _basicCard.Controls.Add(_sourceField);
            _basicCard.Controls.Add(_headField);
            _basicCard.Controls.Add(_deputyField);

            // Branches
            _branchesPanel = new Panel
            {
                BackColor = Color.Transparent
            };
            _branchesTitle = MakeCardTitle("الأفرع المعنية * (مع إمكانية تحديد المستلم اختيارياً)");
            _branchesCard = new UiCard();
            _branchesCard.Controls.Add(_branchesTitle);
            _branchesCard.Controls.Add(_branchesPanel);

            // Presentation
            _hasPresentationSwitch = new UiSwitch
            {
                AutoSize = false,
                Text = "له عرض شخصي؟",
                AccessibleName = "له عرض شخصي؟"
            };
            _presentationPanel = new Panel
            {
                Visible = false,
                BackColor = Color.Transparent
            };
            _presenterInput = new UiInput { AccessibleName = "القائم بالعرض" };
            _scheduledAtPicker = new UiDateTimePicker
            {
                Value = DateTime.Now.AddHours(1),
                AccessibleName = "تاريخ ووقت العرض"
            };
            _notesInput = new UiInput { Multiline = true, Height = 84, AccessibleName = "ملاحظات العرض" };
            _presenterField = new UiField("القائم بالعرض", _presenterInput);
            _scheduledField = new UiField("تاريخ ووقت العرض *", _scheduledAtPicker);
            _notesField = new UiField("ملاحظات", _notesInput);

            _presentationPanel.Controls.Add(_presenterField);
            _presentationPanel.Controls.Add(_scheduledField);
            _presentationPanel.Controls.Add(_notesField);

            _hasPresentationSwitch.CheckedChanged += (_, _) =>
            {
                _presentationPanel.Visible = _hasPresentationSwitch.Checked;
                SyncLayout();
            };

            _presCard = new UiCard();
            _presCard.Controls.Add(_hasPresentationSwitch);
            _presCard.Controls.Add(_presentationPanel);

            // Attachments
            _attCaption = new Label
            {
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = "المرفقات",
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };
            _addFilesButton = new UiButton
            {
                Text = "إرفاق ملفات (صور / PDF)",
                Variant = UiButtonVariant.Outline,
                Height = FaxTheme.CompactControlHeight
            };
            _addFilesButton.Click += (_, _) => PickAttachments();
            _removeFileButton = new UiButton
            {
                Text = "إزالة المرفق المحدد",
                Variant = UiButtonVariant.Danger,
                Height = FaxTheme.CompactControlHeight
            };
            _removeFileButton.Click += (_, _) => RemoveSelectedAttachment();
            _attachmentsList = new UiListBox();

            _attCard = new UiCard();
            _attCard.Controls.Add(_attCaption);
            _attCard.Controls.Add(_addFilesButton);
            _attCard.Controls.Add(_removeFileButton);
            _attCard.Controls.Add(_attachmentsList);

            _stack.Controls.Add(_basicCard);
            _stack.Controls.Add(_branchesCard);
            _stack.Controls.Add(_presCard);
            _stack.Controls.Add(_attCard);
            _scroll.Controls.Add(_stack);

            // Footer
            _footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = FaxTheme.Surface
            };
            _footer.Paint += (_, e) =>
            {
                using var pen = new Pen(FaxTheme.Border, 1f);
                e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
            };

            _saveButton = new UiButton
            {
                Text = _faxId.HasValue ? "حفظ التعديلات" : "حفظ الفاكس",
                LoadingText = "جارٍ الحفظ...",
                Variant = UiButtonVariant.Primary,
                Width = 150,
                Height = FaxTheme.ControlHeight
            };
            _saveButton.Click += async (_, _) => await SaveAsync();

            _cancelButton = new UiButton
            {
                Text = "إلغاء",
                Variant = UiButtonVariant.Outline,
                DialogResult = DialogResult.Cancel,
                Width = 100,
                Height = FaxTheme.ControlHeight
            };
            _cancelButton.Click += (_, _) => Close();

            _footer.Controls.Add(_saveButton);
            _footer.Controls.Add(_cancelButton);
            _footer.Resize += (_, _) => LayoutFooter();
            CancelButton = _cancelButton;

            Controls.Add(_scroll);
            Controls.Add(_footer);
            Controls.Add(_banner);

            _scroll.Resize += (_, _) => SyncLayout();
            _subjectInput.SizeChanged += (_, _) => SyncLayout();
            _registryInput.SizeChanged += (_, _) => SyncLayout();
            _sourceCombo.SizeChanged += (_, _) => SyncLayout();

            SyncLayout();
            LayoutFooter();

            Shown += async (_, _) =>
            {
                SyncLayout();
                LayoutFooter();
                await LoadFormDataAsync();
            };
        }

        private static Label MakeCardTitle(string text)
        {
            return new Label
            {
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = text,
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };
        }

        private void LayoutFooter()
        {
            if (_footer == null || _saveButton == null || _cancelButton == null)
                return;

            var right = _footer.ClientSize.Width - FaxTheme.Space4;
            var y = (_footer.Height - FaxTheme.ControlHeight) / 2;
            _saveButton.Location = new Point(Math.Max(0, right - _saveButton.Width), y);
            _cancelButton.Location = new Point(Math.Max(0, _saveButton.Left - FaxTheme.Space2 - _cancelButton.Width), y);
        }

        private void SyncLayout()
        {
            if (_syncingLayout || _stack == null || _scroll == null || _basicCard == null)
                return;

            _syncingLayout = true;
            try
            {
                var pad = FaxTheme.Space4;
                var reserve = SystemInformation.VerticalScrollBarWidth;
                var width = Math.Max(480, _scroll.ClientSize.Width - reserve - pad * 2);
                var inner = width - CardPadX * 2;
                var stackHeight = pad;

                // Basic card
                var y = CardPadTop;
                _basicTitle.SetBounds(CardPadX, y, inner, TitleHeight);
                y += TitleHeight + TitleGap;

                LayoutField(_registryField, CardPadX, y, inner);
                y += _registryField.Height + FieldGap;
                LayoutField(_subjectField, CardPadX, y, inner);
                y += _subjectField.Height + FieldGap;
                LayoutField(_sourceField, CardPadX, y, inner);
                y += _sourceField.Height + FieldGap;
                LayoutField(_headField, CardPadX, y, inner);
                y += _headField.Height + FieldGap;
                LayoutField(_deputyField, CardPadX, y, inner);
                y += _deputyField.Height + CardPadBottom;

                PlaceCard(_basicCard, pad, stackHeight, width, y);
                stackHeight += y + FaxTheme.Space3;

                // Branches card
                y = CardPadTop;
                _branchesTitle.SetBounds(CardPadX, y, inner, TitleHeight);
                y += TitleHeight + TitleGap;

                var rowY = 0;
                foreach (var row in _branchControls)
                {
                    row.SetBounds(0, rowY, inner, BranchRowControl.RowHeight);
                    rowY += BranchRowControl.RowHeight + 2;
                }
                if (_branchControls.Count == 0)
                    rowY = BranchRowControl.RowHeight;

                _branchesPanel.SetBounds(CardPadX, y, inner, rowY);
                y += rowY + CardPadBottom;

                PlaceCard(_branchesCard, pad, stackHeight, width, y);
                stackHeight += y + FaxTheme.Space3;

                // Presentation card
                y = CardPadTop;
                _hasPresentationSwitch.SetBounds(CardPadX, y, inner, FaxTheme.ControlHeight);
                y += FaxTheme.ControlHeight + TitleGap;

                if (_hasPresentationSwitch.Checked)
                {
                    var py = 0;
                    _presenterField.SetBounds(0, py, inner, _presenterField.Height);
                    py += _presenterField.Height + FieldGap;
                    _scheduledField.SetBounds(0, py, inner, _scheduledField.Height);
                    py += _scheduledField.Height + FieldGap;
                    _notesField.SetBounds(0, py, inner, _notesField.Height);
                    py += _notesField.Height;

                    _presentationPanel.SetBounds(CardPadX, y, inner, py);
                    y += py + 4;
                }
                else
                {
                    _presentationPanel.SetBounds(CardPadX, y, inner, 0);
                }
                y += CardPadBottom - (TitleGap);

                PlaceCard(_presCard, pad, stackHeight, width, y);
                stackHeight += y + FaxTheme.Space3;

                // Attachments card
                y = CardPadTop;
                _attCaption.SetBounds(CardPadX, y, inner, 24);
                y += 24 + 6;

                var addW = Math.Min(208, inner);
                var removeW = Math.Min(168, Math.Max(0, inner - addW - 8));
                _addFilesButton.SetBounds(CardPadX, y, addW, FaxTheme.CompactControlHeight);
                _removeFileButton.SetBounds(CardPadX + addW + 8, y, removeW, FaxTheme.CompactControlHeight);
                y += FaxTheme.CompactControlHeight + 10;

                _attachmentsList.SetBounds(CardPadX, y, inner, 140);
                y += 140 + CardPadBottom;

                PlaceCard(_attCard, pad, stackHeight, width, y);
                stackHeight += y + pad;

                _stack.SetBounds(0, 0, width + pad * 2, stackHeight);
                _scroll.AutoScrollMinSize = new Size(width + pad * 2, stackHeight);
            }
            finally
            {
                _syncingLayout = false;
            }
        }

        private static void LayoutField(Control field, int x, int y, int width)
        {
            field.SetBounds(x, y, width, field.Height);
        }

        private static void PlaceCard(UiCard card, int x, int y, int width, int height)
        {
            card.SetBounds(x, y, width, height);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            SyncLayout();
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
                        SyncLayout();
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

                SyncLayout();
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
                _attachmentsList.Items.Add($"[محفوظ]  {a.FileName}  —  {Math.Max(1, a.Size / 1024)} KB");
            foreach (var f in _addedFiles)
                _attachmentsList.Items.Add($"[جديد]  {f.Name}  —  {Math.Max(1, f.Data.Length / 1024)} KB");
        }

        private async Task SaveAsync()
        {
            _banner.Clear();
            _subjectInput.SetError(null);
            SyncLayout();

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
                {
                    _subjectInput.SetError("موضوع الفاكس مطلوب.");
                    SyncLayout();
                }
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

        private sealed class BranchRowControl : Panel
        {
            public const int RowHeight = 46;

            private const int CheckWidth = 186;
            private const int ComboWidth = 220;
            private const int PickerWidth = 176;
            private const int Gap = 10;

            private readonly UiCheckBox _check;
            private readonly UiComboBox _soldierCombo;
            private readonly UiDateTimePicker _receivedPicker;
            private readonly IReadOnlyList<Soldier> _soldiers;
            private bool _lockedExisting;

            public BranchRowControl(Branch branch, IReadOnlyList<Soldier> soldiers)
            {
                Branch = branch;
                _soldiers = soldiers;
                Margin = new Padding(0);
                BackColor = Color.Transparent;

                _check = new UiCheckBox
                {
                    Text = branch.Name,
                    AutoSize = false,
                    Height = FaxTheme.ControlHeight,
                    BackColor = Color.Transparent,
                    AccessibleName = $"الفرع — {branch.Name}"
                };
                _soldierCombo = new UiComboBox
                {
                    Enabled = false,
                    AccessibleName = $"المستلم — {branch.Name}"
                };
                _soldierCombo.Items.Add("— بدون تحديد مستلم —");
                foreach (var s in soldiers)
                    _soldierCombo.Items.Add(s.Name);
                _soldierCombo.SelectedIndex = 0;

                _receivedPicker = new UiDateTimePicker
                {
                    Enabled = false,
                    Value = DateTime.Now,
                    AccessibleName = $"وقت الاستلام — {branch.Name}"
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

                Height = RowHeight;
            }

            public Branch Branch { get; }
            public bool IsChecked => _check.Checked;

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                if (_check == null || _soldierCombo == null || _receivedPicker == null)
                    return;

                var right = ClientSize.Width - 4;
                var y = Math.Max(0, (RowHeight - FaxTheme.ControlHeight) / 2);
                var checkX = Math.Max(0, right - CheckWidth);
                _check.SetBounds(checkX, y, CheckWidth, FaxTheme.ControlHeight);

                var comboWidth = Math.Max(120, Math.Min(ComboWidth, checkX - Gap - 4));
                var comboX = Math.Max(0, checkX - Gap - comboWidth);
                _soldierCombo.SetBounds(comboX, y, comboWidth, FaxTheme.ControlHeight);

                var pickerWidth = Math.Max(120, Math.Min(PickerWidth, comboX - Gap - 4));
                var pickerX = Math.Max(0, comboX - Gap - pickerWidth);
                _receivedPicker.SetBounds(pickerX, y, pickerWidth, FaxTheme.ControlHeight);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using var pen = new Pen(FaxTheme.Border, 1f);
                e.Graphics.DrawLine(pen, 0, Height - 1, ClientSize.Width, Height - 1);
            }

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
