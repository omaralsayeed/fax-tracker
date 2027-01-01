using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class DeliveryForm : FaxForm
    {
        private const string SoldierFieldLabel = "المستلم من مجندي الفرع *";

        private readonly ServerServices _services;
        private readonly int? _singleFaxId;
        private readonly IReadOnlyList<int>? _bulkFaxIds;
        private readonly UiComboBox _branchCombo;
        private readonly UiComboBox _soldierCombo;
        private readonly UiDatePicker _receivedDatePicker;
        private readonly UiInput _receivedTimeInput;
        private readonly UiBanner _banner;
        private readonly UiButton _saveBtn;
        private readonly List<Branch> _branches = new List<Branch>();
        private readonly List<Soldier> _soldiers = new List<Soldier>();
        private readonly UiCard _card;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly Label _faxInfoLabel;
        private readonly UiField _branchField;
        private readonly UiField _soldierField;
        private readonly UiField _dateField;
        private readonly UiField _timeField;
        private readonly FlowLayoutPanel _footer;
        private bool _layingOut;
        private bool _soldierLoading;
        private int _soldierLoadVersion;
        private int _loadedSoldiersBranchId = -1;
        private CancellationTokenSource? _soldierLoadCts;
        private CancellationTokenSource? _initCts;

        public DeliveryForm(ServerServices services, int faxId, IReadOnlyList<Branch> branches)
            : this(services, faxId, null, branches)
        {
        }

        public DeliveryForm(ServerServices services, IReadOnlyList<int> bulkFaxIds, IReadOnlyList<Branch> branches)
            : this(services, null, bulkFaxIds, branches)
        {
        }

        private DeliveryForm(
            ServerServices services,
            int? singleFaxId,
            IReadOnlyList<int>? bulkFaxIds,
            IReadOnlyList<Branch> branches)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _singleFaxId = singleFaxId;
            _bulkFaxIds = bulkFaxIds;
            _branches.AddRange(branches);

            Text = _singleFaxId.HasValue ? "تسجيل تسليم الفاكس" : "تسجيل تسليم جماعي للفاكسات";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ApplyDialogBounds(null, 540, 462);

            _card = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(22, 20, 22, 18) };

            // Note: with RightToLeftLayout enabled, MiddleLeft renders visually on the right,
            // aligned with the field captions and inputs below.
            _titleLabel = new Label
            {
                AutoSize = false,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = Text,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            _subtitleLabel = new Label
            {
                AutoSize = false,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = _singleFaxId.HasValue
                    ? string.Empty
                    : $"سيتم تسجيل تسليم {_bulkFaxIds?.Count ?? 0} فاكس إلى الفرع والمستلم المحددين؛ الفاكسات التي سُلِّمت مسبقاً لهذا الفرع سيتم تخطيها تلقائياً.",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Visible = !_singleFaxId.HasValue
            };

            _faxInfoLabel = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.InfoText,
                BackColor = Color.Transparent,
                Text = string.Empty,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Visible = false
            };

            _banner = new UiBanner { Dock = DockStyle.None };

            _branchCombo = new UiComboBox
            {
                AccessibleName = "الفرع المستلم",
                Enabled = false
            };
            _branchCombo.SelectedIndexChanged += async (_, _) => await LoadSoldiersAsync();
            _branchField = new UiField("الفرع المستلم *", _branchCombo);

            _soldierCombo = new UiComboBox
            {
                AccessibleName = "المستلم من مجندي الفرع",
                Enabled = false
            };
            _soldierField = new UiField(SoldierFieldLabel, _soldierCombo);

            // Use the same custom Arabic calendar popup (UiCalendarPopup) as "إلى تاريخ" in advanced filters,
            // paired with a compact time input since receipt requires date + time.
            _receivedDatePicker = new UiDatePicker
            {
                Value = DateTime.Today,
                ShowCheckBox = false,
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "yyyy-MM-dd",
                AccessibleName = "تاريخ استلام الفرع"
            };

            _receivedTimeInput = new UiInput
            {
                Text = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture),
                MaxLength = 5,
                MinimumSize = new Size(90, FaxTheme.ControlHeight),
                AccessibleName = "وقت استلام الفرع (ساعة:دقيقة)"
            };
            _receivedTimeInput.Leave += (_, _) =>
            {
                if (TryParseTime(_receivedTimeInput.Text, out var t))
                    _receivedTimeInput.Text = t.ToString("HH:mm", CultureInfo.InvariantCulture);
            };

            _dateField = new UiField("تاريخ استلام الفرع *", _receivedDatePicker);
            _timeField = new UiField("الوقت", _receivedTimeInput);

            _footer = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0),
                Margin = new Padding(0)
            };

            _saveBtn = new UiButton
            {
                Text = "تسجيل التسليم",
                LoadingText = "جارٍ تسجيل التسليم...",
                Variant = UiButtonVariant.Primary,
                Width = 152,
                Enabled = false,
                Margin = new Padding(0, 0, FaxTheme.Space2, 0)
            };
            _saveBtn.Click += async (_, _) => await SaveAsync();

            var cancelBtn = new UiButton
            {
                Text = "إلغاء",
                Variant = UiButtonVariant.Outline,
                DialogResult = DialogResult.Cancel,
                Width = 92,
                Margin = new Padding(0)
            };
            cancelBtn.Click += (_, _) => Close();

            _footer.Controls.Add(_saveBtn);
            _footer.Controls.Add(cancelBtn);
            AcceptButton = _saveBtn;
            CancelButton = cancelBtn;

            _card.Controls.Add(_footer);
            _card.Controls.Add(_timeField);
            _card.Controls.Add(_dateField);
            _card.Controls.Add(_soldierField);
            _card.Controls.Add(_branchField);
            _card.Controls.Add(_banner);
            _card.Controls.Add(_faxInfoLabel);
            _card.Controls.Add(_subtitleLabel);
            _card.Controls.Add(_titleLabel);
            Controls.Add(_card);

            _card.Layout += (_, _) => LayoutDialog();
            _card.Resize += (_, _) => LayoutDialog();
            _banner.SizeChanged += (_, _) => LayoutDialog();
            _banner.VisibleChanged += (_, _) => LayoutDialog();
            LayoutDialog();

            Shown += async (_, _) => await InitializeAsync();
        }

        public BulkResult? BulkResult { get; private set; }

        private void LayoutDialog()
        {
            if (_layingOut || _card == null || _titleLabel == null)
                return;

            _layingOut = true;
            try
            {
                var pad = _card.Padding;
                var width = Math.Max(200, _card.ClientSize.Width - pad.Horizontal);
                var x = pad.Left;
                var y = pad.Top;

                _titleLabel.SetBounds(x, y, width, 32);
                y += 36;

                if (!string.IsNullOrWhiteSpace(_subtitleLabel.Text))
                {
                    _subtitleLabel.Visible = true;
                    var subFlags = TextFormatFlags.WordBreak | TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix;
                    var subH = TextRenderer.MeasureText(
                        _subtitleLabel.Text,
                        _subtitleLabel.Font,
                        new Size(Math.Max(1, width), int.MaxValue),
                        subFlags).Height;
                    subH = Math.Max(24, Math.Min(68, subH + 2));
                    _subtitleLabel.SetBounds(x, y, width, subH);
                    y += subH + 6;
                }
                else
                {
                    _subtitleLabel.Visible = false;
                }

                if (_faxInfoLabel.Visible)
                {
                    _faxInfoLabel.SetBounds(x, y, width, 24);
                    y += 30;
                }

                if (_banner.Visible)
                {
                    _banner.Width = width;
                    _banner.SetBounds(x, y, width, Math.Max(44, _banner.Height));
                    y += _banner.Height + 10;
                }

                _branchField.SetBounds(x, y, width, _branchField.Height);
                y += _branchField.Height + 8;
                _soldierField.SetBounds(x, y, width, _soldierField.Height);
                y += _soldierField.Height + 8;
                const int timeFieldWidth = 136;
                const int dateTimeGap = 10;
                var dateFieldWidth = Math.Max(120, width - timeFieldWidth - dateTimeGap);
                // Visual order (RTL): date field on the right, time field on the left — each with its label above its box.
                _timeField.SetBounds(x, y, timeFieldWidth, _timeField.Height);
                _dateField.SetBounds(x + timeFieldWidth + dateTimeGap, y, dateFieldWidth, _dateField.Height);

                const int footerHeight = 44;
                var rowBottom = Math.Max(_dateField.Bottom, _timeField.Bottom);
                var footerTop = Math.Max(rowBottom + 20, _card.ClientSize.Height - pad.Bottom - footerHeight);
                _footer.SetBounds(x, footerTop, width, footerHeight);
            }
            finally
            {
                _layingOut = false;
            }
        }

        private async Task InitializeAsync()
        {
            _initCts?.Cancel();
            _initCts?.Dispose();
            var cts = new CancellationTokenSource();
            _initCts = cts;

            _branchCombo.Enabled = false;
            _soldierCombo.Enabled = false;
            _saveBtn.Enabled = false;

            if (_singleFaxId.HasValue)
            {
                try
                {
                    var details = await _services.Faxes.GetAsync(_singleFaxId.Value, cts.Token);
                    if (IsDisposed || cts.IsCancellationRequested || details == null)
                        return;

                    var subject = (details.Subject ?? string.Empty).Trim();
                    if (subject.Length > 70)
                        subject = subject.Substring(0, 70) + "…";
                    _faxInfoLabel.Text = string.IsNullOrEmpty(subject)
                        ? $"رقم القيد: {details.RegistryNo}"
                        : $"رقم القيد: {details.RegistryNo}  •  الموضوع: {subject}";
                    _faxInfoLabel.Visible = true;

                    // Limit choices to branches this fax is actually addressed to (among active branches),
                    // placing not-yet-delivered branches first for convenience.
                    var recipients = details.Recipients;
                    var addressed = _branches.Where(b => recipients.Any(r => r.BranchId == b.Id)).ToList();
                    if (addressed.Count > 0)
                    {
                        var pending = addressed.Where(b => !recipients.Any(r => r.BranchId == b.Id && r.ReceivedAt.HasValue)).ToList();
                        var done = addressed.Where(b => recipients.Any(r => r.BranchId == b.Id && r.ReceivedAt.HasValue)).ToList();
                        _branches.Clear();
                        _branches.AddRange(pending.Concat(done));
                    }

                    LayoutDialog();
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (IsDisposed || cts.IsCancellationRequested)
                        return;
                    AsyncRunner.LogException(ex);
                    // Non-fatal: continue with active branches; the server still validates fax addressing.
                }
            }

            if (IsDisposed || cts.IsCancellationRequested)
                return;

            _branchCombo.BeginUpdate();
            try
            {
                _branchCombo.Items.Clear();
                foreach (var b in _branches)
                    _branchCombo.Items.Add(b.Name);
            }
            finally
            {
                _branchCombo.EndUpdate();
            }

            _branchCombo.Enabled = _branches.Count > 0;
            if (_branches.Count > 0)
            {
                _branchCombo.SelectedIndex = 0;
            }
            else
            {
                _banner.ShowMessage(UiBannerKind.Warning, "لا توجد أفرع نشطة متاحة لتسجيل التسليم. يُرجى تفعيل فرع من شاشة الأفرع والحسابات.");
                LayoutDialog();
            }
        }

        private async Task LoadSoldiersAsync()
        {
            var version = ++_soldierLoadVersion;
            _soldierLoadCts?.Cancel();
            _soldierLoadCts?.Dispose();
            var cts = new CancellationTokenSource();
            _soldierLoadCts = cts;

            _soldiers.Clear();
            _loadedSoldiersBranchId = -1;
            _soldierCombo.BeginUpdate();
            try
            {
                _soldierCombo.Items.Clear();
            }
            finally
            {
                _soldierCombo.EndUpdate();
            }
            _soldierCombo.Enabled = false;
            _saveBtn.Enabled = false;

            var idx = _branchCombo.SelectedIndex;
            if (idx < 0 || idx >= _branches.Count)
            {
                _soldierLoading = false;
                _soldierField.Label = SoldierFieldLabel;
                LayoutDialog();
                return;
            }

            var branch = _branches[idx];
            _soldierLoading = true;
            _soldierField.Label = "المستلم من مجندي الفرع * (جارٍ تحميل المجندين...)";
            _banner.Clear();
            LayoutDialog();

            try
            {
                var list = await _services.Soldiers.ListActiveAsync(branch.Id, cts.Token);
                if (IsDisposed || cts.IsCancellationRequested || version != _soldierLoadVersion)
                    return;

                // Defense-in-depth: never list a soldier that does not belong to the selected branch.
                var valid = list.Where(s => s.BranchId == branch.Id && !s.IsDischarged).ToList();
                _soldiers.AddRange(valid);
                _loadedSoldiersBranchId = branch.Id;

                _soldierCombo.BeginUpdate();
                try
                {
                    foreach (var s in _soldiers)
                        _soldierCombo.Items.Add(s.Name);
                }
                finally
                {
                    _soldierCombo.EndUpdate();
                }

                if (_soldiers.Count > 0)
                {
                    _soldierCombo.SelectedIndex = 0;
                }
                else
                {
                    _banner.ShowMessage(
                        UiBannerKind.Warning,
                        $"لا يوجد مجندون نشطون في فرع «{branch.Name}». يمكنك إضافة مجندين من الأفرع والحسابات ← إضافة جنود.");
                }
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer branch selection or dialog closing.
            }
            catch (Exception ex)
            {
                if (IsDisposed || cts.IsCancellationRequested || version != _soldierLoadVersion)
                    return;
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, "تعذّر تحميل قائمة مجندي الفرع: " + AsyncRunner.ToArabicErrorMessage(ex));
            }
            finally
            {
                if (!IsDisposed && version == _soldierLoadVersion)
                {
                    _soldierLoading = false;
                    _soldierField.Label = SoldierFieldLabel;
                    _soldierCombo.Enabled = true;
                    _saveBtn.Enabled = true;
                    LayoutDialog();
                }
            }
        }

        private async Task SaveAsync()
        {
            if (_saveBtn.IsLoading)
                return;

            _banner.Clear();
            LayoutDialog();
            var bIdx = _branchCombo.SelectedIndex;
            var sIdx = _soldierCombo.SelectedIndex;

            if (bIdx < 0 || bIdx >= _branches.Count)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "يرجى اختيار الفرع المستلم أولاً.");
                LayoutDialog();
                return;
            }

            var branchId = _branches[bIdx].Id;
            if (_soldierLoading)
            {
                _banner.ShowMessage(UiBannerKind.Info, "جارٍ تحميل مجندي الفرع المحدد، يرجى الانتظار لحظات ثم اختيار المستلم.");
                LayoutDialog();
                return;
            }

            if (_loadedSoldiersBranchId != branchId || _soldierCombo.Items.Count != _soldiers.Count)
            {
                await LoadSoldiersAsync();
                _banner.ShowMessage(UiBannerKind.Warning, "تم تحديث قائمة مجندي الفرع المحدد. يرجى اختيار المستلم من القائمة.");
                LayoutDialog();
                return;
            }

            if (sIdx < 0 || sIdx >= _soldiers.Count || sIdx >= _soldierCombo.Items.Count)
            {
                var hint = _soldiers.Count == 0
                    ? "لا يوجد مجندون نشطون تابعون لهذا الفرع. أضف مجنداً للفرع من شاشة الأفرع والحسابات أولاً."
                    : "يرجى اختيار المستلم (أحد مجندي الفرع المحدد) من القائمة.";
                _banner.ShowMessage(UiBannerKind.Warning, hint);
                LayoutDialog();
                return;
            }

            var soldier = _soldiers[sIdx];
            if (soldier.BranchId != branchId || soldier.IsDischarged)
            {
                await LoadSoldiersAsync();
                _banner.ShowMessage(UiBannerKind.Warning, "المجند المختار غير تابع لهذا الفرع أو تم تسريحه. تم تحديث القائمة، يرجى إعادة الاختيار.");
                LayoutDialog();
                return;
            }

            var soldierId = soldier.Id;
            if (!TryParseTime(_receivedTimeInput.Text, out var timeOfDay))
            {
                _banner.ShowMessage(UiBannerKind.Warning, "صيغة وقت الاستلام غير صحيحة. يُرجى إدخال الوقت بصيغة 24 ساعة (مثال: 14:30).");
                _receivedTimeInput.FocusInput();
                LayoutDialog();
                return;
            }
            var receivedAt = _receivedDatePicker.Value.Date.Add(timeOfDay.TimeOfDay);

            _saveBtn.IsLoading = true;
            _branchCombo.Enabled = false;
            _soldierCombo.Enabled = false;
            try
            {
                await AsyncRunner.RunAsync(this, async ct =>
                {
                    if (_singleFaxId.HasValue)
                    {
                        await _services.Delivery.DeliverAsync(_singleFaxId.Value, branchId, soldierId, receivedAt, ct);
                    }
                    else if (_bulkFaxIds != null)
                    {
                        BulkResult = await _services.Delivery.DeliverManyAsync(_bulkFaxIds, branchId, soldierId, receivedAt, ct);
                    }

                    DialogResult = DialogResult.OK;
                    Close();
                });
            }
            finally
            {
                if (!IsDisposed)
                {
                    _saveBtn.IsLoading = false;
                    _branchCombo.Enabled = _branches.Count > 0;
                    _soldierCombo.Enabled = true;
                }
            }
        }

        private static bool TryParseTime(string? raw, out DateTime time)
        {
            time = default;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            var chars = raw!.Trim().ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '\u0660' && chars[i] <= '\u0669')
                    chars[i] = (char)('0' + (chars[i] - '\u0660'));
                else if (chars[i] >= '\u06F0' && chars[i] <= '\u06F9')
                    chars[i] = (char)('0' + (chars[i] - '\u06F0'));
                else if (chars[i] == '\u066A' || chars[i] == '：')
                    chars[i] = ':';
            }

            return DateTime.TryParseExact(
                new string(chars),
                new[] { "HH:mm", "H:mm" },
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out time);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _soldierLoadVersion++;
            _soldierLoadCts?.Cancel();
            _initCts?.Cancel();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _soldierLoadCts?.Dispose();
                _initCts?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
