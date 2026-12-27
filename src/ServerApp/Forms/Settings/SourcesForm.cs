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
    internal sealed class SourcesForm : FaxForm
    {
        private readonly ServerServices _services;
        private readonly UiDataGrid _grid;
        private readonly UiInput _nameInput;
        private readonly List<Source> _sources = new List<Source>();

        public SourcesForm(ServerServices services)
        {
            _services = services;
            Text = "إدارة جهات الوارد";
            ApplyDialogBounds(null, 640, 560);

            var topCard = new UiCard { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            _nameInput = new UiInput { Width = 260, AccessibleName = "اسم جهة الوارد", Margin = new Padding(4) };

            var addBtn = new UiButton { Text = "إضافة", Variant = UiButtonVariant.Primary, Width = 100, Margin = new Padding(4) };
            addBtn.Click += async (_, _) => await AddAsync();

            var renameBtn = new UiButton { Text = "تعديل الاسم", Variant = UiButtonVariant.Outline, Width = 115, Margin = new Padding(4) };
            renameBtn.Click += async (_, _) => await RenameAsync();

            var deleteBtn = new UiButton { Text = "حذف", Variant = UiButtonVariant.Danger, Width = 96, Margin = new Padding(4) };
            deleteBtn.Click += async (_, _) => await DeleteAsync();

            flow.Controls.Add(_nameInput);
            flow.Controls.Add(addBtn);
            flow.Controls.Add(renameBtn);
            flow.Controls.Add(deleteBtn);
            topCard.Controls.Add(flow);

            var gridCard = new UiCard { Dock = DockStyle.Fill };
            _grid = new UiDataGrid();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "جهة الوارد" });
            _grid.SelectionChanged += (_, _) =>
            {
                if (_grid.CurrentRow != null && _grid.CurrentRow.Index >= 0 && _grid.CurrentRow.Index < _sources.Count)
                    _nameInput.Text = _sources[_grid.CurrentRow.Index].Name;
            };
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(topCard);

            Shown += async (_, _) => await LoadAsync();
        }

        private Source? SelectedSource =>
            _grid.CurrentRow != null && _grid.CurrentRow.Index >= 0 && _grid.CurrentRow.Index < _sources.Count
                ? _sources[_grid.CurrentRow.Index]
                : null;

        private async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                var list = await _services.Sources.ListAsync(ct);
                _sources.Clear();
                _sources.AddRange(list);
                _grid.Rows.Clear();
                foreach (var s in _sources)
                    _grid.Rows.Add(s.Name);
            });
        }

        private async Task AddAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Sources.AddAsync(_nameInput.Text, ct);
                _nameInput.Text = string.Empty;
                await LoadAsync();
                UiToast.ShowToast(this, "تمت إضافة جهة الوارد.");
            });
        }

        private async Task RenameAsync()
        {
            var src = SelectedSource;
            if (src == null) return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Sources.RenameAsync(src.Id, _nameInput.Text, ct);
                await LoadAsync();
                UiToast.ShowToast(this, "تم تعديل الاسم.");
            });
        }

        private async Task DeleteAsync()
        {
            var src = SelectedSource;
            if (src == null) return;

            if (!UiConfirmDialog.Show(this, "حذف جهة الوارد", $"حذف '{src.Name}' من القائمة؟ ستحتفظ الفاكسات القديمة بالاسم.", danger: true))
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Sources.DeleteAsync(src.Id, ct);
                _nameInput.Text = string.Empty;
                await LoadAsync();
                UiToast.ShowToast(this, "تم حذف جهة الوارد.");
            });
        }
    }
}
