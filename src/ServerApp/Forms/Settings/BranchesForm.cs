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
            _services = services ?? throw new ArgumentNullException(nameof(services));
            Text = "إدارة الأفرع والحسابات";
            ApplyDialogBounds(null, 900, 680);

            var header = new UiSectionHeader
            {
                Title = "الأفرع والحسابات",
                Subtitle = "إنشاء أفرع وحسابات قاعدة البيانات الخاصة بها وإدارة حالتها وكلمات المرور"
            };

            _banner = new UiBanner { Dock = DockStyle.Top };

            _nameInput = new UiInput { AccessibleName = "اسم الفرع" };
            _userInput = new UiInput { AccessibleName = "اسم مستخدم قاعدة البيانات" };
            _passInput = new UiInput { UseSystemPasswordChar = true, AccessibleName = "كلمة المرور" };

            var addBtn = MakeButton("إضافة فرع", UiButtonVariant.Primary, 112);
            addBtn.Click += async (_, _) => await AddAsync();

            var toggleBtn = MakeButton("تفعيل / تعطيل", UiButtonVariant.Outline, 122);
            toggleBtn.Click += async (_, _) => await ToggleActiveAsync();

            var resetPassBtn = MakeButton("تغيير كلمة المرور", UiButtonVariant.Outline, 140);
            resetPassBtn.Click += async (_, _) => await ResetPasswordAsync();

            var soldiersBtn = MakeButton("المجندون", UiButtonVariant.Secondary, 104);
            soldiersBtn.Click += (_, _) => OpenSoldiers();

            var deleteBtn = MakeButton("حذف الفرع", UiButtonVariant.Danger, 104);
            deleteBtn.Click += async (_, _) => await DeleteAsync();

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
            flow.Controls.Add(MakeField("اسم الفرع *", _nameInput, 196));
            flow.Controls.Add(MakeField("اسم مستخدم DB *", _userInput, 162));
            flow.Controls.Add(MakeField("كلمة المرور *", _passInput, 162));
            flow.Controls.Add(addBtn);
            flow.Controls.Add(toggleBtn);
            flow.Controls.Add(resetPassBtn);
            flow.Controls.Add(soldiersBtn);
            flow.Controls.Add(deleteBtn);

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
            _grid.Columns.Add(CreateFillColumn("Name", "اسم الفرع", 45, 180));
            _grid.Columns.Add(CreateFillColumn("DbUser", "حساب قاعدة البيانات", 35, 150));
            _grid.Columns.Add(CreateFillColumn("Status", "الحالة", 20, 96));
            _grid.CellPainting += Grid_CellPainting;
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

        private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Status")
                return;
            if (e.RowIndex >= _branches.Count)
                return;

            var selected = _grid.Rows[e.RowIndex].Selected;
            UiGridPaint.PaintRowBackground(_grid, e.Graphics, e.CellBounds, selected, e.RowIndex % 2 == 1);
            var active = _branches[e.RowIndex].IsActive;
            UiGridPaint.PaintPill(
                e.Graphics,
                e.CellBounds,
                active ? "نشط" : "معطل",
                active ? SemanticStatus.Delivered : SemanticStatus.Overdue);
            using var pen = new Pen(FaxTheme.Border, 1f);
            e.Graphics.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right - 1, e.CellBounds.Bottom - 1);
            e.Handled = true;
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
    }
}
