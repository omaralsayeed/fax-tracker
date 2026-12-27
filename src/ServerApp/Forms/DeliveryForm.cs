using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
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
        private readonly DateTimePicker _receivedAtPicker;
        private readonly UiBanner _banner;
        private readonly UiButton _saveBtn;
        private readonly List<Branch> _branches = new List<Branch>();
        private readonly List<Soldier> _soldiers = new List<Soldier>();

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
            _services = services;
            _singleFaxId = singleFaxId;
            _bulkFaxIds = bulkFaxIds;
            _branches.AddRange(branches);

            Text = _singleFaxId.HasValue ? "تسليم فاكس لفرع" : $"تسليم جماعي ({_bulkFaxIds?.Count ?? 0} فاكس)";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ApplyDialogBounds(null, 480, 380);

            var card = new UiCard { Dock = DockStyle.Fill };

            _banner = new UiBanner { Dock = DockStyle.Top };

            var branchLbl = CreateLabel("الفرع");
            _branchCombo = new UiComboBox { Dock = DockStyle.Top, AccessibleName = "الفرع" };
            foreach (var b in _branches)
                _branchCombo.Items.Add(b.Name);
            _branchCombo.SelectedIndexChanged += async (_, _) => await LoadSoldiersAsync();

            var soldierLbl = CreateLabel("المستلم (المجند)");
            _soldierCombo = new UiComboBox { Dock = DockStyle.Top, AccessibleName = "المجند المستلم" };

            var timeLbl = CreateLabel("تاريخ ووقت الاستلام");
            _receivedAtPicker = new DateTimePicker
            {
                Dock = DockStyle.Top,
                RightToLeft = RightToLeft.Yes,
                RightToLeftLayout = true,
                Font = FaxTheme.Body,
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "yyyy-MM-dd HH:mm",
                Value = DateTime.Now
            };

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Color.Transparent,
                Padding = new Padding(0, FaxTheme.Space2, 0, 0)
            };

            _saveBtn = new UiButton
            {
                Text = "تسجيل التسليم",
                LoadingText = "جارٍ الحفظ...",
                Variant = UiButtonVariant.Primary,
                Width = 140
            };
            _saveBtn.Click += async (_, _) => await SaveAsync();

            var cancelBtn = new UiButton
            {
                Text = "إلغاء",
                Variant = UiButtonVariant.Outline,
                DialogResult = DialogResult.Cancel,
                Width = 96
            };
            cancelBtn.Click += (_, _) => Close();

            footer.Controls.Add(_saveBtn);
            footer.Controls.Add(cancelBtn);
            AcceptButton = _saveBtn;
            CancelButton = cancelBtn;

            card.Controls.Add(footer);
            card.Controls.Add(_receivedAtPicker);
            card.Controls.Add(timeLbl);
            card.Controls.Add(_soldierCombo);
            card.Controls.Add(soldierLbl);
            card.Controls.Add(_branchCombo);
            card.Controls.Add(branchLbl);
            card.Controls.Add(_banner);

            Controls.Add(card);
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
            });
        }

        private async Task SaveAsync()
        {
            _banner.Clear();
            var bIdx = _branchCombo.SelectedIndex;
            var sIdx = _soldierCombo.SelectedIndex;

            if (bIdx < 0 || bIdx >= _branches.Count)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "اختر الفرع أولاً.");
                return;
            }
            if (sIdx < 0 || sIdx >= _soldiers.Count)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "لا يوجد مجند نشط مختار لهذا الفرع.");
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

        private static Label CreateLabel(string text) => new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            Font = FaxTheme.CaptionBold,
            ForeColor = FaxTheme.MutedForeground,
            Text = text,
            TextAlign = ContentAlignment.BottomLeft
        };
    }
}
