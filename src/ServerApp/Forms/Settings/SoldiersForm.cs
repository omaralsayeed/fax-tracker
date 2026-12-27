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
            _services = services;
            _branch = branch;
            Text = $"المجندون — {branch.Name}";
            ApplyDialogBounds(null, 760, 620);

            _banner = new UiBanner { Dock = DockStyle.Top };

            var addCard = new UiCard { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };

            _nameInput = new UiInput { Width = 200, AccessibleName = "اسم المجند", Margin = new Padding(4) };
            _mobileInput = new UiInput { Width = 150, AccessibleName = "رقم الهاتف", Margin = new Padding(4) };
            _dischargePicker = new UiDatePicker { Width = 150, Value = DateTime.Today.AddMonths(6), Margin = new Padding(4) };

            var addBtn = new UiButton { Text = "إضافة مجند", Variant = UiButtonVariant.Primary, Width = 120, Margin = new Padding(4) };
            addBtn.Click += async (_, _) => await AddAsync();

            var editBtn = new UiButton { Text = "تحديث المحدد", Variant = UiButtonVariant.Outline, Width = 120, Margin = new Padding(4) };
            editBtn.Click += async (_, _) => await UpdateSelectedAsync();

            flow.Controls.Add(Wrap("الاسم *", _nameInput));
            flow.Controls.Add(Wrap("الهاتف", _mobileInput));
            flow.Controls.Add(Wrap("تاريخ التسريح", _dischargePicker));
            flow.Controls.Add(addBtn);
            flow.Controls.Add(editBtn);
            addCard.Controls.Add(flow);

            var gridCard = new UiCard { Dock = DockStyle.Fill };
            _grid = new UiDataGrid();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "الاسم" });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Mobile", HeaderText = "الهاتف" });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DischargeDate", HeaderText = "تاريخ التسريح" });
            _grid.SelectionChanged += (_, _) => PopulateFromSelection();
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(addCard);
            Controls.Add(_banner);

            Shown += async (_, _) => await LoadAsync();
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
        }

        private void PopulateFromSelection()
        {
            if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _soldiers.Count)
                return;

            var s = _soldiers[_grid.CurrentRow.Index];
            _nameInput.Text = s.Name;
            _mobileInput.Text = s.Mobile ?? string.Empty;
            _dischargePicker.Value = s.DischargeDate;
        }

        private async Task AddAsync()
        {
            _banner.Clear();
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Soldiers.AddAsync(
                    new Soldier(0, _branch.Id, _nameInput.Text, _mobileInput.Text, _dischargePicker.Value.Date, false),
                    ct);
                _nameInput.Text = string.Empty;
                _mobileInput.Text = string.Empty;
                await LoadAsync();
                UiToast.ShowToast(this, "تمت إضافة المجند.");
            });
        }

        private async Task UpdateSelectedAsync()
        {
            if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _soldiers.Count)
                return;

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

        private static Panel Wrap(string label, Control inner)
        {
            var p = new Panel { AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(4) };
            var l = new Label { Dock = DockStyle.Top, Height = 18, Font = FaxTheme.CaptionBold, ForeColor = FaxTheme.MutedForeground, Text = label };
            inner.Dock = DockStyle.Top;
            p.Controls.Add(inner);
            p.Controls.Add(l);
            return p;
        }
    }
}
