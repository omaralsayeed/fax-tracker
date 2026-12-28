using System;
using System.Collections.Generic;
using System.Drawing;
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
        private readonly ServerServices _services;
        private readonly int? _singleFaxId;
        private readonly IReadOnlyList<int>? _bulkFaxIds;
        private readonly UiComboBox _branchCombo;
        private readonly UiComboBox _soldierCombo;
        private readonly UiDateTimePicker _receivedAtPicker;
        private readonly UiBanner _banner;
        private readonly UiButton _saveBtn;
        private readonly List<Branch> _branches = new List<Branch>();
        private readonly List<Soldier> _soldiers = new List<Soldier>();
        private readonly UiCard _card;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly UiField _branchField;
        private readonly UiField _soldierField;
        private readonly UiField _timeField;
        private readonly FlowLayoutPanel _footer;
        private bool _layingOut;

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

            Text = _singleFaxId.HasValue ? "تسليم فاكس لفرع" : $"تسليم جماعي ({_bulkFaxIds?.Count ?? 0} فاكس)";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ApplyDialogBounds(null, 480, 468);

            _card = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 16) };

            _titleLabel = new Label
            {
                AutoSize = false,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = "تسجيل تسليم فاكس",
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };

            _subtitleLabel = new Label
            {
                AutoSize = false,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = _singleFaxId.HasValue
                    ? "اختر الفرع والمستلم وسجّل وقت الاستلام"
                    : $"سيتم تسليم {_bulkFaxIds?.Count ?? 0} فاكس إلى الفرع المحدد",
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };

            _banner = new UiBanner();

            _branchCombo = new UiComboBox { AccessibleName = "الفرع" };
            foreach (var b in _branches)
                _branchCombo.Items.Add(b.Name);
            _branchCombo.SelectedIndexChanged += async (_, _) => await LoadSoldiersAsync();
            _branchField = new UiField("الفرع", _branchCombo);

            _soldierCombo = new UiComboBox { AccessibleName = "المجند المستلم" };
            _soldierField = new UiField("المستلم (المجند)", _soldierCombo);

            _receivedAtPicker = new UiDateTimePicker
            {
                Value = DateTime.Now,
                AccessibleName = "تاريخ ووقت الاستلام"
            };
            _timeField = new UiField("تاريخ ووقت الاستلام", _receivedAtPicker);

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
                LoadingText = "جارٍ الحفظ...",
                Variant = UiButtonVariant.Primary,
                Width = 140,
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
            _card.Controls.Add(_soldierField);
            _card.Controls.Add(_branchField);
            _card.Controls.Add(_banner);
            _card.Controls.Add(_subtitleLabel);
            _card.Controls.Add(_titleLabel);
            Controls.Add(_card);

            _card.Layout += (_, _) => LayoutDialog();
            _card.Resize += (_, _) => LayoutDialog();
            _banner.SizeChanged += (_, _) => LayoutDialog();
            LayoutDialog();

            Shown += async (_, _) =>
            {
                if (_branches.Count > 0)
                    _branchCombo.SelectedIndex = 0;
                else
                    _banner.ShowMessage(UiBannerKind.Warning, "لا توجد أفرع متاحة للتسليم.");
                await Task.CompletedTask;
            };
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

                _titleLabel.SetBounds(x, y, width, 28);
                y += 30;
                _subtitleLabel.SetBounds(x, y, width, 22);
                y += 28;

                if (_banner.Visible)
                {
                    _banner.SetBounds(x, y, width, Math.Max(40, _banner.Height));
                    y += _banner.Height + 10;
                }

                _branchField.SetBounds(x, y, width, _branchField.Height);
                y += _branchField.Height + 8;
                _soldierField.SetBounds(x, y, width, _soldierField.Height);
                y += _soldierField.Height + 8;
                _timeField.SetBounds(x, y, width, _timeField.Height);

                const int footerHeight = 42;
                var footerTop = Math.Max(y + _timeField.Height + 18, _card.ClientSize.Height - pad.Bottom - footerHeight);
                _footer.SetBounds(x, footerTop, width, footerHeight);
            }
            finally
            {
                _layingOut = false;
            }
        }

        private async Task LoadSoldiersAsync()
        {
            _soldiers.Clear();
            _soldierCombo.Items.Clear();

            var idx = _branchCombo.SelectedIndex;
            if (idx < 0 || idx >= _branches.Count)
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                var list = await _services.Soldiers.ListActiveAsync(_branches[idx].Id, ct);
                _soldiers.AddRange(list);
                foreach (var s in _soldiers)
                    _soldierCombo.Items.Add(s.Name);

                if (_soldiers.Count > 0)
                    _soldierCombo.SelectedIndex = 0;
                else
                    _banner.ShowMessage(UiBannerKind.Warning, "لا يوجد مجندون نشطون في هذا الفرع.");
            });
        }

        private async Task SaveAsync()
        {
            _banner.Clear();
            LayoutDialog();
            var bIdx = _branchCombo.SelectedIndex;
            var sIdx = _soldierCombo.SelectedIndex;

            if (bIdx < 0 || bIdx >= _branches.Count)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "اختر الفرع أولاً.");
                LayoutDialog();
                return;
            }
            if (sIdx < 0 || sIdx >= _soldiers.Count)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "لا يوجد مجند نشط مختار لهذا الفرع.");
                LayoutDialog();
                return;
            }

            var branchId = _branches[bIdx].Id;
            var soldierId = _soldiers[sIdx].Id;
            var receivedAt = _receivedAtPicker.Value;

            _saveBtn.IsLoading = true;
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
                    _saveBtn.IsLoading = false;
            }
        }
    }
}
