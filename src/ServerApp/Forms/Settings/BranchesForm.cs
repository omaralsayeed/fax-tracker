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
    internal sealed class BranchesForm : FaxForm
    {
        private readonly ServerServices _services;
        private readonly UiDataGrid _grid;
        private readonly UiInput _nameInput;
        private readonly UiInput _userInput;
        private readonly UiInput _passInput;
        private readonly UiBanner _banner;
        private readonly List<Branch> _branches = new List<Branch>();

        public BranchesForm(ServerServices services)
        {
            _services = services;
            Text = "إدارة الأفرع والحسابات";
            ApplyDialogBounds(null, 880, 660);

            _banner = new UiBanner { Dock = DockStyle.Top };

            var addCard = new UiCard { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };

            _nameInput = new UiInput { Width = 200, AccessibleName = "اسم الفرع", Margin = new Padding(4) };
            _userInput = new UiInput { Width = 160, AccessibleName = "اسم المستخدم", Margin = new Padding(4) };
            _passInput = new UiInput { Width = 160, UseSystemPasswordChar = true, AccessibleName = "كلمة المرور", Margin = new Padding(4) };

            var addBtn = new UiButton { Text = "إضافة فرع", Variant = UiButtonVariant.Primary, Width = 120, Margin = new Padding(4) };
            addBtn.Click += async (_, _) => await AddAsync();

            var toggleBtn = new UiButton { Text = "تفعيل / تعطيل", Variant = UiButtonVariant.Outline, Width = 125, Margin = new Padding(4) };
            toggleBtn.Click += async (_, _) => await ToggleActiveAsync();

            var resetPassBtn = new UiButton { Text = "تغيير كلمة المرور", Variant = UiButtonVariant.Outline, Width = 140, Margin = new Padding(4) };
            resetPassBtn.Click += async (_, _) => await ResetPasswordAsync();

            var soldiersBtn = new UiButton { Text = "المجندون", Variant = UiButtonVariant.Secondary, Width = 110, Margin = new Padding(4) };
            soldiersBtn.Click += (_, _) => OpenSoldiers();

            var deleteBtn = new UiButton { Text = "حذف الفرع", Variant = UiButtonVariant.Danger, Width = 110, Margin = new Padding(4) };
            deleteBtn.Click += async (_, _) => await DeleteAsync();

            flow.Controls.Add(Wrap("اسم الفرع *", _nameInput));
            flow.Controls.Add(Wrap("اسم مستخدم DB *", _userInput));
            flow.Controls.Add(Wrap("كلمة المرور *", _passInput));
            flow.Controls.Add(addBtn);
            flow.Controls.Add(toggleBtn);
            flow.Controls.Add(resetPassBtn);
            flow.Controls.Add(soldiersBtn);
            flow.Controls.Add(deleteBtn);
            addCard.Controls.Add(flow);

            var gridCard = new UiCard { Dock = DockStyle.Fill };
            _grid = new UiDataGrid();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "اسم الفرع" });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DbUser", HeaderText = "حساب قاعدة البيانات" });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "الحالة" });
            _grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < _branches.Count && _grid.Columns[e.ColumnIndex].Name == "Status")
                {
                    var st = FaxTheme.Status(_branches[e.RowIndex].IsActive ? SemanticStatus.Delivered : SemanticStatus.Overdue);
                    e.CellStyle.BackColor = st.BackColor;
                    e.CellStyle.ForeColor = st.ForeColor;
                }
            };
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(addCard);
            Controls.Add(_banner);

            Shown += async (_, _) => await LoadAsync();
        }

        private Branch? SelectedBranch =>
            _grid.CurrentRow != null && _grid.CurrentRow.Index >= 0 && _grid.CurrentRow.Index < _branches.Count
                ? _branches[_grid.CurrentRow.Index]
                : null;

        private async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                var list = await _services.Branches.ListAsync(includeInactive: true, ct);
                _branches.Clear();
                _branches.AddRange(list);
                _grid.Rows.Clear();
                foreach (var b in _branches)
                    _grid.Rows.Add(b.Name, b.DbUsername, b.IsActive ? "نشط" : "معطل");
            });
        }

        private async Task AddAsync()
        {
            _banner.Clear();
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Branches.AddAsync(_nameInput.Text, _userInput.Text, _passInput.Text, ct);
                _nameInput.Text = string.Empty;
                _userInput.Text = string.Empty;
                _passInput.Text = string.Empty;
                await LoadAsync();
                UiToast.ShowToast(this, "تم إنشاء الفرع وحسابه بنجاح.");
            });
        }

        private async Task ToggleActiveAsync()
        {
            var branch = SelectedBranch;
            if (branch == null) return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Branches.SetActiveAsync(branch.Id, !branch.IsActive, ct);
                await LoadAsync();
                UiToast.ShowToast(this, branch.IsActive ? "تم تعطيل الفرع." : "تم تفعيل الفرع.");
            });
        }

        private async Task ResetPasswordAsync()
        {
            var branch = SelectedBranch;
            if (branch == null) return;
            if (string.IsNullOrEmpty(_passInput.Text))
            {
                _banner.ShowMessage(UiBannerKind.Warning, "أدخل كلمة المرور الجديدة في حقل كلمة المرور ثم اضغط تغيير.");
                return;
            }

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Accounts.ResetPasswordAsync(branch.DbUsername, _passInput.Text, ct);
                _passInput.Text = string.Empty;
                UiToast.ShowToast(this, "تم تحديث كلمة مرور الفرع.");
            });
        }

        private void OpenSoldiers()
        {
            var branch = SelectedBranch;
            if (branch == null) return;

            using var dlg = new SoldiersForm(_services, branch);
            dlg.ShowDialog(this);
        }

        private async Task DeleteAsync()
        {
            var branch = SelectedBranch;
            if (branch == null) return;

            if (!UiConfirmDialog.Show(this, "تأكيد حذف الفرع", $"هل تريد حذف فرع '{branch.Name}' نهائياً؟", danger: true))
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Branches.DeleteAsync(branch.Id, ct);
                await LoadAsync();
                UiToast.ShowToast(this, "تم حذف الفرع.");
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
