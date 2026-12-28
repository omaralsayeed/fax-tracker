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
            _services = services ?? throw new ArgumentNullException(nameof(services));
            Text = "إدارة جهات الوارد";
            ApplyDialogBounds(null, 680, 600);

            var header = new UiSectionHeader
            {
                Title = "جهات الوارد",
                Subtitle = "الجهات التي ترد منها الفاكسات — يمكن إضافة جهة أو تعديل اسمها أو حذفها"
            };

            _nameInput = new UiInput { AccessibleName = "اسم جهة الوارد" };

            var addBtn = MakeButton("إضافة", UiButtonVariant.Primary, 92);
            addBtn.Click += async (_, _) => await AddAsync();

            var renameBtn = MakeButton("تعديل الاسم", UiButtonVariant.Outline, 116);
            renameBtn.Click += async (_, _) => await RenameAsync();

            var deleteBtn = MakeButton("حذف", UiButtonVariant.Danger, 88);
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
            flow.Controls.Add(new UiField("اسم جهة الوارد", _nameInput)
            {
                Width = 260,
                Margin = new Padding(0, 0, FaxTheme.Space2, 0)
            });
            flow.Controls.Add(addBtn);
            flow.Controls.Add(renameBtn);
            flow.Controls.Add(deleteBtn);

            var topCard = new UiCard
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0),
                Padding = new Padding(16, 12, 16, 12)
            };
            topCard.Controls.Add(flow);

            var gridCard = new UiCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, FaxTheme.Space3, 0, 0),
                Padding = new Padding(12, 10, 12, 10)
            };
            _grid = new UiDataGrid();
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Name",
                HeaderText = "جهة الوارد",
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 100,
                MinimumWidth = 160
            });
            _grid.SelectionChanged += (_, _) =>
            {
                if (_grid.CurrentRow != null && _grid.CurrentRow.Index >= 0 && _grid.CurrentRow.Index < _sources.Count)
                    _nameInput.Text = _sources[_grid.CurrentRow.Index].Name;
            };
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(topCard);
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
