using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private const int TitleHeight = 34;
        private const int TitleGap = 8;
        private const int FieldGap = 10;

        private readonly ServerServices _services;
        private readonly int? _faxId;
        private readonly UiBanner _banner;
        private readonly UiInput _subjectInput;
        private readonly UiComboBox _sourceCombo;
        private readonly UiButton _sourceButton;
        private ToolStripDropDown? _activeSourcePopup;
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
        private readonly Panel _attachmentsPanel;
        private readonly List<AttachmentRowControl> _attachmentRows = new List<AttachmentRowControl>();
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
        private bool _restoringScroll;
        private bool _scrollRestorePending;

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
            _registryInput = new UiInput { ReadOnly = true, Text = _faxId.HasValue ? string.Empty : "..." };
            _subjectInput = new UiInput { MaxLength = FaxValidator.MaxSubjectLength, AccessibleName = "موضوع الفاكس" };
            _sourceCombo = new UiComboBox { AccessibleName = "جهة الوارد", Visible = false };
            _sourceButton = new UiButton
            {
                Text = "اختر جهة الوارد",
                Variant = UiButtonVariant.Outline,
                Height = FaxTheme.ControlHeight,
                AccessibleName = "جهة الوارد",
            };
            _sourceButton.IconGlyph = UiIcons.Building;
            _sourceButton.Click += (_, _) => ShowSourcePicker();
            _headEndorsementInput = new UiInput { Multiline = true, Height = 92, AccessibleName = "تأشيرة رئيس الشعبة" };
            _deputyEndorsementInput = new UiInput { Multiline = true, Height = 92, AccessibleName = "تأشيرة نائب رئيس الشعبة" };

            _registryField = new UiField("رقم القيد", _registryInput);
            _subjectField = new UiField("موضوع الفاكس *", _subjectInput);
            _sourceField = new UiField("جهة الوارد *", _sourceButton);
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
            _branchesTitle = MakeCardTitle("الأفرع المعنية *");
            _branchesCard = new UiCard();
            _branchesCard.Controls.Add(_branchesTitle);
            _branchesCard.Controls.Add(_branchesPanel);

            // Presentation
            _hasPresentationSwitch = new UiSwitch
            {
                AutoSize = false,
                Height = FaxTheme.ControlHeight,
                Text = "له عرض شخصي",
                AccessibleName = "له عرض شخصي"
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
                TextAlign = ContentAlignment.MiddleLeft,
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
            _removeFileButton.Click += (_, _) => RemoveCheckedAttachments();
            _attachmentsPanel = new Panel
            {
                AutoScroll = true,
                BackColor = Color.Transparent
            };

            _attCard = new UiCard();
            _attCard.Controls.Add(_attCaption);
            _attCard.Controls.Add(_addFilesButton);
            _attCard.Controls.Add(_removeFileButton);
            _attCard.Controls.Add(_attachmentsPanel);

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
                // In an RTL label, MiddleLeft renders at the visual right edge.
                TextAlign = ContentAlignment.MiddleLeft,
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
            if (_syncingLayout || _restoringScroll || _stack == null || _scroll == null || _basicCard == null)
                return;

            _syncingLayout = true;
            try
            {
                // Keep the current scroll position while the layout is rebuilt.
                var scrollY = _restoringScroll ? 0 : Math.Max(0, -_scroll.AutoScrollPosition.Y);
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
                var switchW = Math.Min(inner, 230);
                var switchX = CardPadX + inner - switchW; // align to visual right edge
                _hasPresentationSwitch.SetBounds(switchX, y, switchW, FaxTheme.ControlHeight);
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

                // Remove button on the left, attach button to its right.
                var removeW = Math.Min(180, inner);
                var addW = Math.Min(300, Math.Max(0, inner - removeW - 8));
                _removeFileButton.SetBounds(CardPadX, y, removeW, FaxTheme.CompactControlHeight);
                _addFilesButton.SetBounds(CardPadX + removeW + 8, y, addW, FaxTheme.CompactControlHeight);
                y += FaxTheme.CompactControlHeight + 10;

                var attRows = _attachmentRows.Count;
                var listHeight = attRows == 0
                    ? 0
                    : Math.Min(attRows, 4) * (AttachmentRowControl.RowHeight + 2) + 2;
                _attachmentsPanel.SetBounds(CardPadX, y, inner, listHeight);
                LayoutAttachmentRows();
                y += listHeight + CardPadBottom;

                PlaceCard(_attCard, pad, stackHeight, width, y);
                stackHeight += y + pad;

                _stack.SetBounds(0, 0, width + pad * 2, stackHeight);
                _scroll.AutoScrollMinSize = new Size(width + pad * 2, stackHeight);
                if (scrollY > 0)
                {
                    var targetY = scrollY;
                    var maxScroll = Math.Max(0, stackHeight - _scroll.ClientSize.Height);
                    if (maxScroll > 0)
                    {
                        _restoringScroll = true;
                        try
                        {
                            _scroll.AutoScrollPosition = new Point(0, Math.Min(targetY, maxScroll));
                        }
                        finally
                        {
                            _restoringScroll = false;
                        }
                        // Some layout passes reset the scroll after SyncLayout returns; restore again.
                        ScheduleScrollRestore(targetY);
                    }
                }
            }
            finally
            {
                _syncingLayout = false;
            }
        }

        private void ScheduleScrollRestore(int targetY)
        {
            if (_scrollRestorePending || IsDisposed || !IsHandleCreated)
                return;
            _scrollRestorePending = true;
            BeginInvoke((Action)(() =>
            {
                _scrollRestorePending = false;
                if (IsDisposed || _scroll.IsDisposed)
                    return;
                var maxScroll = Math.Max(0, _scroll.AutoScrollMinSize.Height - _scroll.ClientSize.Height);
                var y = Math.Min(targetY, maxScroll);
                if (-_scroll.AutoScrollPosition.Y == y)
                    return;
                _restoringScroll = true;
                try
                {
                    _scroll.AutoScrollPosition = new Point(0, y);
                }
                finally
                {
                    _restoringScroll = false;
                }
            }));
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
            // Disable form during data loading to prevent UI interaction
            var previousEnabled = this.Enabled;
            var previousCursor = this.Cursor;
            this.Enabled = false;
            this.Cursor = Cursors.WaitCursor;

            try
            {
                var sources = await _services.Sources.ListAsync();
                _sources.Clear();
                _sources.AddRange(sources);
                _sourceCombo.Items.Clear();
                foreach (var s in _sources)
                    _sourceCombo.Items.Add(s.Name);
                if (_sources.Count > 0)
                    _sourceCombo.SelectedIndex = 0;
                UpdateSourceButtonText();

                if (!_faxId.HasValue)
                {
                    try
                    {
                        var preview = await _services.Faxes.PreviewNextRegistryNoAsync();
                        if (!string.IsNullOrWhiteSpace(preview))
                            _registryInput.Text = preview ?? "...";
                    }
                    catch
                    {
                        if (string.IsNullOrWhiteSpace(_registryInput.Text))
                            _registryInput.Text = "تلقائي عند الحفظ";
                    }
                }

                var branches = await _services.Branches.ListAsync(includeInactive: false);
                _branchesPanel.Controls.Clear();
                _branchControls.Clear();

                foreach (var branch in branches)
                {
                    var soldiers = await _services.Soldiers.ListActiveAsync(branch.Id);
                    var ctrl = new BranchRowControl(branch, soldiers);
                    _branchControls.Add(ctrl);
                    _branchesPanel.Controls.Add(ctrl);
                }

                if (_faxId.HasValue)
                {
                    var details = await _services.Faxes.GetAsync(_faxId.Value);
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
                    UpdateSourceButtonText();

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
            }
            finally
            {
                this.Enabled = previousEnabled;
                this.Cursor = previousCursor;
                SyncLayout();
            }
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

        private void RemoveCheckedAttachments()
        {
            var removedAny = false;
            for (var i = _attachmentRows.Count - 1; i >= 0; i--)
            {
                var row = _attachmentRows[i];
                if (!row.Checked)
                    continue;

                if (row.Existing != null)
                {
                    _removedAttachmentIds.Add(row.Existing.Id);
                    _existingAttachments.Remove(row.Existing);
                    removedAny = true;
                }
                else if (row.Added != null)
                {
                    _addedFiles.Remove(row.Added);
                    removedAny = true;
                }
            }

            if (removedAny)
                RefreshAttachmentsList();
        }

        private void PreviewExistingAttachment(AttachmentInfo attachment)
        {
            AttachmentViewer.Show(this, attachment, _services.Attachments.CopyToAsync);
        }

        private void PreviewAddedAttachment(PreparedFile file)
        {
            AttachmentViewer.ShowPrepared(this, file);
        }

        private void RefreshAttachmentsList()
        {
            _attachmentsPanel.SuspendLayout();
            _attachmentsPanel.Controls.Clear();
            _attachmentRows.Clear();

            foreach (var a in _existingAttachments)
            {
                var att = a;
                var row = new AttachmentRowControl(
                    $"{a.FileName}  —  {Math.Max(1, a.Size / 1024)} KB",
                    () => PreviewExistingAttachment(att))
                {
                    Existing = att
                };
                _attachmentRows.Add(row);
                _attachmentsPanel.Controls.Add(row);
            }

            foreach (var f in _addedFiles)
            {
                var file = f;
                var row = new AttachmentRowControl(
                    $"{f.Name}  —  {Math.Max(1, f.Data.Length / 1024)} KB",
                    () => PreviewAddedAttachment(file))
                {
                    Added = file
                };
                _attachmentRows.Add(row);
                _attachmentsPanel.Controls.Add(row);
            }

            _attachmentsPanel.ResumeLayout();
            SyncLayout();
        }

        private void LayoutAttachmentRows()
        {
            if (_attachmentsPanel == null)
                return;

            var needScroll = _attachmentRows.Count > 4;
            var rowWidth = Math.Max(200, _attachmentsPanel.ClientSize.Width - (needScroll ? SystemInformation.VerticalScrollBarWidth + 2 : 0));
            var y = 0;
            foreach (var row in _attachmentRows)
            {
                row.SetBounds(0, y, rowWidth, AttachmentRowControl.RowHeight);
                y += AttachmentRowControl.RowHeight + 2;
            }
            _attachmentsPanel.AutoScrollMinSize = new Size(0, y);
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

        private void UpdateSourceButtonText()
        {
            if (_sourceCombo.SelectedIndex >= 0 && _sourceCombo.SelectedIndex < _sources.Count)
                _sourceButton.Text = _sources[_sourceCombo.SelectedIndex].Name;
            else
                _sourceButton.Text = "اختر جهة الوارد";
        }

        private void ShowSourcePicker()
        {
            if (_activeSourcePopup != null)
            {
                var old = _activeSourcePopup;
                _activeSourcePopup = null;
                if (!old.IsDisposed) old.Close();
            }

            var popupWidth = Math.Max(280, _sourceButton.Width);
            var popup = new SourceSelectPopup(
                "اختر جهة الوارد",
                _sources,
                _sourceCombo.SelectedIndex,
                popupWidth,
                idx =>
                {
                    if (idx >= 0 && idx < _sources.Count)
                        _sourceCombo.SelectedIndex = idx;
                    UpdateSourceButtonText();
                });
            popup.Closed += (_, _) =>
            {
                if (ReferenceEquals(_activeSourcePopup, popup))
                    _activeSourcePopup = null;
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke((Action)(() => { if (!popup.IsDisposed) popup.Dispose(); }));
            };
            _activeSourcePopup = popup;

            var screenPoint = _sourceButton.PointToScreen(new Point(_sourceButton.Width - popupWidth, _sourceButton.Height + 4));
            var workArea = Screen.FromControl(_sourceButton).WorkingArea;
            if (screenPoint.X < workArea.Left + 8) screenPoint.X = workArea.Left + 8;
            if (screenPoint.X + popupWidth > workArea.Right - 8) screenPoint.X = Math.Max(workArea.Left + 8, workArea.Right - popupWidth - 8);
            if (screenPoint.Y + popup.Height > workArea.Bottom - 8)
                screenPoint.Y = Math.Max(workArea.Top + 8, _sourceButton.PointToScreen(Point.Empty).Y - popup.Height - 4);
            popup.Show(screenPoint);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _activeSourcePopup != null)
            {
                var p = _activeSourcePopup;
                _activeSourcePopup = null;
                if (!p.IsDisposed) p.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class SourceSelectPopup : ToolStripDropDown
        {
            private readonly IReadOnlyList<Source> _all;
            private readonly Action<int> _onSelected;
            private readonly Panel _listPanel;
            private readonly UiInput? _searchBox;
            private readonly int _popupWidth;
            private readonly int _selectedIndex;

            public SourceSelectPopup(string title, IReadOnlyList<Source> items, int selectedIndex, int width, Action<int> onSelected)
            {
                _all = items;
                _onSelected = onSelected;
                _selectedIndex = selectedIndex;
                _popupWidth = Math.Max(280, width);

                AutoSize = true;
                DropShadowEnabled = true;
                Margin = Padding.Empty;
                Padding = Padding.Empty;
                BackColor = FaxTheme.Surface;
                RightToLeft = RightToLeft.Yes;

                var showSearch = items.Count >= 6;
                var visibleCount = Math.Max(1, Math.Min(8, items.Count));
                var listHeight = items.Count == 0 ? 54 : visibleCount * 38 + 8;
                const int headerH = 42;
                var searchH = showSearch ? 46 : 0;
                var totalH = headerH + searchH + listHeight + 2;

                var container = new Panel
                {
                    RightToLeft = RightToLeft.Yes,
                    BackColor = FaxTheme.Surface,
                    Size = new Size(_popupWidth, totalH),
                    Padding = new Padding(1)
                };
                container.Paint += (_, e) =>
                {
                    using var pen = new Pen(FaxTheme.BorderStrong, 1f);
                    e.Graphics.DrawRectangle(pen, 0, 0, container.Width - 1, container.Height - 1);
                };

                var header = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = headerH,
                    BackColor = FaxTheme.Secondary,
                    Padding = new Padding(12, 0, 12, 0)
                };
                var titleLabel = new Label
                {
                    Dock = DockStyle.Fill,
                    Font = FaxTheme.BodyBold,
                    ForeColor = FaxTheme.SidebarText,
                    Text = title,
                    TextAlign = ContentAlignment.MiddleLeft,
                    UseMnemonic = false
                };
                header.Controls.Add(titleLabel);

                Panel? searchWrap = null;
                if (showSearch)
                {
                    searchWrap = new Panel
                    {
                        Dock = DockStyle.Top,
                        Height = searchH,
                        BackColor = FaxTheme.SurfaceMuted,
                        Padding = new Padding(10, 6, 10, 6)
                    };
                    _searchBox = new UiInput
                    {
                        Dock = DockStyle.Fill,
                        AccessibleName = "بحث في جهات الوارد"
                    };
                    _searchBox.TextChanged += (_, _) => Rebuild(_searchBox.Text);
                    searchWrap.Controls.Add(_searchBox);
                }

                _listPanel = new Panel
                {
                    Dock = DockStyle.Fill,
                    AutoScroll = true,
                    BackColor = FaxTheme.Surface,
                    Padding = new Padding(6, 4, 6, 4)
                };

                container.Controls.Add(_listPanel);
                if (searchWrap != null) container.Controls.Add(searchWrap);
                container.Controls.Add(header);

                var host = new ToolStripControlHost(container)
                {
                    Margin = Padding.Empty,
                    Padding = Padding.Empty,
                    AutoSize = false,
                    Size = container.Size
                };
                Items.Add(host);

                Rebuild(null);
            }

            private void Rebuild(string? query)
            {
                _listPanel.SuspendLayout();
                _listPanel.Controls.Clear();
                var q = (query ?? string.Empty).Trim();
                var y = 4;
                var any = false;
                for (int i = 0; i < _all.Count; i++)
                {
                    var s = _all[i];
                    if (q.Length > 0 && s.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    any = true;
                    var idx = i;
                    var row = new SourceRow(s.Name, idx == _selectedIndex)
                    {
                        Location = new Point(6, y),
                        Size = new Size(Math.Max(120, _popupWidth - 14 - SystemInformation.VerticalScrollBarWidth), 36)
                    };
                    row.Click += (_, _) =>
                    {
                        _onSelected(idx);
                        if (!IsDisposed && IsHandleCreated)
                            BeginInvoke((Action)(() => { if (!IsDisposed) Close(); }));
                        else if (!IsDisposed) Close();
                    };
                    _listPanel.Controls.Add(row);
                    y += 38;
                }

                if (!any)
                {
                    _listPanel.Controls.Add(new Label
                    {
                        Text = string.IsNullOrEmpty(q) ? "لا توجد جهات وارد." : "لا توجد نتائج مطابقة.",
                        Font = FaxTheme.Caption,
                        ForeColor = FaxTheme.MutedForeground,
                        AutoSize = false,
                        TextAlign = ContentAlignment.MiddleCenter,
                        Location = new Point(6, 8),
                        Size = new Size(Math.Max(120, _popupWidth - 14), 36)
                    });
                }
                _listPanel.ResumeLayout();
            }

            private sealed class SourceRow : Control
            {
                private readonly bool _selected;
                private bool _hovered;
                public SourceRow(string text, bool selected)
                {
                    SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                    RightToLeft = RightToLeft.Yes;
                    Font = FaxTheme.Body;
                    Text = text;
                    _selected = selected;
                    Cursor = Cursors.Hand;
                }
                protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
                protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(FaxTheme.Surface);
                    var rect = new Rectangle(2, 1, Math.Max(1, Width - 5), Math.Max(1, Height - 3));
                    if (_hovered || _selected)
                    {
                        var fill = _selected ? Color.FromArgb(40, FaxTheme.Primary) : FaxTheme.SurfaceMuted;
                        using var path = FaxTheme.CreateRoundedRect(rect, 6);
                        using var bg = new SolidBrush(fill);
                        g.FillPath(bg, path);
                    }
                    var textRect = new Rectangle(rect.Left + 10, rect.Top, rect.Width - 20, rect.Height);
                    var color = _selected ? FaxTheme.Primary : FaxTheme.Foreground;
                    var font = _selected ? FaxTheme.BodyBold : FaxTheme.Body;
                    TextRenderer.DrawText(g, Text, font, textRect, color,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
        }

        private sealed class AttachmentRowControl : Panel
        {
            public const int RowHeight = 42;
            private const int PreviewWidth = 104;
            private readonly BoldCheckBox _check;
            private readonly UiButton _previewButton;

            public AttachmentRowControl(string text, Action onPreview)
            {
                Margin = new Padding(0);
                BackColor = Color.Transparent;

                _check = new BoldCheckBox
                {
                    Text = text,
                    AccessibleName = $"المرفق — {text}"
                };
                _previewButton = new UiButton
                {
                    Text = "معاينة",
                    Variant = UiButtonVariant.Outline,
                    Width = PreviewWidth,
                    Height = FaxTheme.CompactControlHeight,
                    AccessibleName = "معاينة المرفق"
                };
                _previewButton.Click += (_, _) => onPreview?.Invoke();

                Controls.Add(_check);
                Controls.Add(_previewButton);
                Height = RowHeight;
            }

            public AttachmentInfo? Existing { get; set; }
            public PreparedFile? Added { get; set; }
            public bool Checked => _check.Checked;

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                if (_check == null || _previewButton == null) return;
                var y = Math.Max(0, (RowHeight - FaxTheme.CompactControlHeight) / 2);
                // The preview button sits at the far left of the row.
                _previewButton.SetBounds(2, y, PreviewWidth, FaxTheme.CompactControlHeight);
                var checkX = _previewButton.Right + 10;
                _check.SetBounds(checkX, 0, Math.Max(80, ClientSize.Width - checkX - 4), RowHeight);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using var pen = new Pen(FaxTheme.Border, 1f);
                e.Graphics.DrawLine(pen, 0, Height - 1, ClientSize.Width, Height - 1);
            }
        }

        private sealed class BoldCheckBox : Control
        {
            private const int BoxSize = 20;
            private bool _checked;
            private bool _locked;
            private bool _hovered;

            public BoldCheckBox()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.SupportsTransparentBackColor |
                    ControlStyles.Selectable |
                    ControlStyles.UserPaint,
                    true);
                RightToLeft = RightToLeft.Yes;
                BackColor = Color.Transparent;
                Font = FaxTheme.BodyBold;
                ForeColor = FaxTheme.Foreground;
                Cursor = Cursors.Hand;
            }

            public bool Checked
            {
                get => _checked;
                set
                {
                    if (_checked == value) return;
                    _checked = value;
                    Invalidate();
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }

            public bool Locked
            {
                get => _locked;
                set
                {
                    _locked = value;
                    Cursor = value ? Cursors.Default : Cursors.Hand;
                    Invalidate();
                }
            }

            public event EventHandler? CheckedChanged;

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                if (!_locked)
                    Checked = !Checked;
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                Invalidate();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && !_locked)
                {
                    e.Handled = true;
                    Checked = !Checked;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                base.OnPaintBackground(e);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                var box = new Rectangle(
                    Math.Max(0, Width - 4 - BoxSize),
                    Math.Max(0, (Height - BoxSize) / 2),
                    BoxSize,
                    BoxSize);

                var fill = _checked
                    ? (_locked ? Color.FromArgb(170, FaxTheme.Primary) : FaxTheme.Primary)
                    : FaxTheme.InputBack;
                var borderColor = _checked
                    ? fill
                    : (_hovered && !_locked ? FaxTheme.Primary : FaxTheme.BorderStrong);

                using (var path = FaxTheme.CreateRoundedRect(box, 5))
                {
                    using (var brush = new SolidBrush(fill))
                        g.FillPath(brush, path);
                    using (var pen = new Pen(borderColor, 1.6f))
                        g.DrawPath(pen, path);
                }

                if (_checked)
                {
                    using var tick = new Pen(Color.White, 2.2f)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                        LineJoin = LineJoin.Round
                    };
                    var cx = box.Left + box.Width / 2f;
                    var cy = box.Top + box.Height / 2f;
                    g.DrawLines(tick, new[]
                    {
                        new PointF(cx - 4.5f, cy + 0.5f),
                        new PointF(cx - 1.2f, cy + 4f),
                        new PointF(cx + 5f, cy - 3.5f)
                    });
                }

                if (Focused)
                {
                    var focusRect = Rectangle.Inflate(box, 2, 2);
                    using var focusPath = FaxTheme.CreateRoundedRect(focusRect, 7);
                    using var focusPen = new Pen(Color.FromArgb(140, FaxTheme.Primary), 1.6f);
                    g.DrawPath(focusPen, focusPath);
                }

                var textRect = new Rectangle(4, 0, Math.Max(1, box.Left - 12), Height);
                var textColor = _locked ? FaxTheme.MutedForeground : ForeColor;
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    textRect,
                    textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private sealed class BranchRowControl : Panel
        {
            public const int RowHeight = 44;
            private readonly BoldCheckBox _check;
            private bool _lockedExisting;

            public BranchRowControl(Branch branch, IReadOnlyList<Soldier> soldiers)
            {
                Branch = branch;
                _ = soldiers;
                Margin = new Padding(0);
                BackColor = Color.Transparent;

                _check = new BoldCheckBox
                {
                    Text = branch.Name,
                    AccessibleName = $"الفرع — {branch.Name}"
                };

                Controls.Add(_check);
                Height = RowHeight;
            }

            public Branch Branch { get; }
            public bool IsChecked => _check.Checked;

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

            public void SetExisting(FaxRecipientInfo info)
            {
                _ = info;
                _lockedExisting = true;
                _check.Checked = true;
                _check.Locked = true;
            }

            public RecipientInput ToInput()
            {
                _ = _lockedExisting;
                return new RecipientInput(Branch.Id, null, null);
            }
        }
    }
}
