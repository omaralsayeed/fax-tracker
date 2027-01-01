using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms.Settings
{
    internal sealed class SoldiersForm : FaxForm
    {
        private readonly ServerServices _services;
        private readonly Branch _branch;
        private readonly UiDataGrid _grid;
        private readonly UiInput _nameInput;
        private readonly UiInput _mobileInput;
        private readonly UiDatePicker _dischargePicker;
        private readonly UiBanner _banner;
        private readonly List<Soldier> _soldiers = new List<Soldier>();

        public SoldiersForm(ServerServices services, Branch branch)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _branch = branch ?? throw new ArgumentNullException(nameof(branch));
            Text = $"المجندون — {branch.Name}";
            ApplyDialogBounds(null, 780, 640);

            var header = new UiSectionHeader
            {
                Title = "المجندون",
                Subtitle = $"إدارة المجندين النشطين في {branch.Name} — يظهرون كخيارات للمستلم عند التسليم"
            };

            _banner = new UiBanner { Dock = DockStyle.Top };

            _nameInput = new UiInput { AccessibleName = "اسم المجند" };
            _mobileInput = new UiInput { AccessibleName = "رقم الهاتف" };
            _dischargePicker = new UiDatePicker
            {
                ShowCheckBox = true,
                Checked = false,
                Value = DateTime.Today.AddMonths(6),
                AccessibleName = "تاريخ التسريح"
            };

            var addBtn = MakeButton("إضافة مجند", UiButtonVariant.Primary, 112);
            addBtn.Click += async (_, _) => await AddAsync();

            var editBtn = MakeButton("تحديث المحدد", UiButtonVariant.Outline, 122);
            editBtn.Click += async (_, _) => await UpdateSelectedAsync();

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent,
                Padding = new Padding(0)
            };
            flow.Controls.Add(MakeField("الاسم *", _nameInput, 200));
            flow.Controls.Add(MakeField("الهاتف", _mobileInput, 150));
            flow.Controls.Add(MakeField("تاريخ التسريح *", _dischargePicker, 172));
            flow.Controls.Add(addBtn);
            flow.Controls.Add(editBtn);

            var addCard = new UiCard
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0),
                Padding = new Padding(16, 12, 16, 12)
            };
            addCard.Controls.Add(flow);

            var gridCard = new UiCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, FaxTheme.Space3, 0, 0),
                Padding = new Padding(12, 10, 12, 10)
            };
            _grid = new UiDataGrid();
            _grid.Columns.Add(CreateFillColumn("Name", "الاسم", 48, 180));
            _grid.Columns.Add(CreateFillColumn("Mobile", "الهاتف", 24, 120));
            _grid.Columns.Add(CreateFillColumn("DischargeDate", "تاريخ التسريح", 28, 130));
            _grid.CellClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    PopulateFromRow(e.RowIndex);
            };
            _grid.KeyUp += (_, e) =>
            {
                if (e.KeyCode is Keys.Up or Keys.Down or Keys.Home or Keys.End)
                    PopulateFromSelection();
            };
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(addCard);
            Controls.Add(_banner);
            Controls.Add(header);

            Shown += async (_, _) => await LoadAsync();
        }

        private static UiButton MakeButton(string text, UiButtonVariant variant, int width)
        {
            return new UiButton
            {
                Text = text,
                Variant = variant,
                Width = width,
                Height = FaxTheme.ControlHeight,
                Margin = new Padding(0, 22, FaxTheme.Space2, 0)
            };
        }

        private static UiField MakeField(string label, Control control, int width)
        {
            return new UiField(label, control)
            {
                Width = width,
                Margin = new Padding(0, 0, FaxTheme.Space2, 0)
            };
        }

        private static DataGridViewTextBoxColumn CreateFillColumn(string name, string header, float weight, int minWidth)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = weight,
                MinimumWidth = minWidth
            };
        }

        private void ClearFields()
        {
            _nameInput.Text = string.Empty;
            _mobileInput.Text = string.Empty;
            _dischargePicker.Checked = false;
        }

        private async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                var list = await _services.Soldiers.ListActiveAsync(_branch.Id, ct);
                _soldiers.Clear();
                _soldiers.AddRange(list);
                _grid.Rows.Clear();
                foreach (var s in _soldiers)
                    _grid.Rows.Add(s.Name, s.Mobile ?? "—", s.DischargeDate.ToString("yyyy-MM-dd"));
            });

            ResetToAddMode();

            // Re-enabling the form or completing dialog activation may focus the grid and
            // auto-select its first row afterwards, so reset again once UI settles.
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && IsHandleCreated)
                        ResetToAddMode();
                }));
            }
        }

        private void ResetToAddMode()
        {
            _grid.ClearSelection();
            _grid.CurrentCell = null;
            ClearFields();
            if (Enabled && CanFocus)
                _nameInput.FocusInput();
        }

        private void PopulateFromSelection()
        {
            if (_grid.SelectedRows.Count == 0 || _grid.CurrentRow == null)
                return;
            PopulateFromRow(_grid.CurrentRow.Index);
        }

        private void PopulateFromRow(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _soldiers.Count)
                return;

            var s = _soldiers[rowIndex];
            _nameInput.Text = s.Name;
            _mobileInput.Text = s.Mobile ?? string.Empty;
            _dischargePicker.Value = s.DischargeDate;
            _dischargePicker.Checked = true;
        }

        private async Task AddAsync()
        {
            _banner.Clear();
            if (!_dischargePicker.Checked)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "يرجى اختيار تاريخ التسريح.");
                return;
            }

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Soldiers.AddAsync(
                    new Soldier(0, _branch.Id, _nameInput.Text, _mobileInput.Text, _dischargePicker.Value.Date, false),
                    ct);
                await LoadAsync();
                UiToast.ShowToast(this, "تمت إضافة المجند.");
            });
        }

        private async Task UpdateSelectedAsync()
        {
            if (_grid.SelectedRows.Count == 0 || _grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _soldiers.Count)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "يرجى اختيار مجند من الجدول أولاً.");
                return;
            }
            if (!_dischargePicker.Checked)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "يرجى اختيار تاريخ التسريح.");
                return;
            }

            _banner.Clear();
            var s = _soldiers[_grid.CurrentRow.Index];
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Soldiers.UpdateAsync(
                    s with { Name = _nameInput.Text, Mobile = _mobileInput.Text, DischargeDate = _dischargePicker.Value.Date },
                    ct);
                await LoadAsync();
                UiToast.ShowToast(this, "تم تحديث بيانات المجند.");
            });
        }
    }
}
