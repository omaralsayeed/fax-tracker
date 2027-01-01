using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private enum RowAction
        {
            None = -1,
            Edit = 0,
            Delete = 1
        }

        private sealed class ActionDef
        {
            public ActionDef(RowAction action, string text, string glyph, int minWidth)
            {
                Action = action;
                Text = text;
                Glyph = glyph;
                MinWidth = minWidth;
            }

            public RowAction Action { get; }
            public string Text { get; }
            public string Glyph { get; }
            public int MinWidth { get; }
            public int MeasuredWidth { get; set; }
        }

        private static readonly ActionDef[] ActionDefs =
        {
            new ActionDef(RowAction.Edit, "تعديل الاسم", UiIcons.PenToSquare, 108),
            new ActionDef(RowAction.Delete, "حذف جهة الوارد", UiIcons.TrashCan, 136)
        };

        private const int ActionGap = 6;
        private const int ActionPadX = 10;
        private const int ActionButtonHeight = 32;

        private readonly ServerServices _services;
        private readonly UiDataGrid _grid;
        private readonly DataGridViewTextBoxColumn _actionsCol;
        private readonly UiInput _nameInput;
        private readonly List<Source> _sources = new List<Source>();

        private int _hoverRow = -1;
        private RowAction _hoverAction = RowAction.None;

        public SourcesForm(ServerServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            Text = "إدارة جهات الوارد";
            ApplyDialogBounds(null, 760, 600);

            var header = new UiSectionHeader
            {
                Title = "جهات الوارد",
                Subtitle = "الجهات التي ترد منها الفاكسات — يمكن إضافة جهة أو تعديل اسمها أو حذفها"
            };

            _nameInput = new UiInput { AccessibleName = "اسم جهة الوارد" };

            var addBtn = MakeButton("إضافة جهة وارد", UiButtonVariant.Primary, 150);
            addBtn.Click += async (_, _) => await AddAsync();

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
                Width = 300,
                Margin = new Padding(0, 0, FaxTheme.Space2, 0)
            });
            flow.Controls.Add(addBtn);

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
            _grid.RowTemplate.Height = 50;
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

            var actionsWidth = MeasureActionsColumnWidth();
            _actionsCol = new DataGridViewTextBoxColumn
            {
                Name = "Actions",
                HeaderText = "الإجراءات",
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = actionsWidth,
                MinimumWidth = actionsWidth
            };
            _actionsCol.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(_actionsCol);

            _grid.CellPainting += Grid_CellPainting;
            _grid.CellMouseMove += Grid_CellMouseMove;
            _grid.CellMouseLeave += Grid_CellMouseLeave;
            _grid.CellMouseClick += Grid_CellMouseClick;
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(topCard);
            Controls.Add(header);

            Shown += async (_, _) => await LoadAsync();
        }

        private static int MeasureActionsColumnWidth()
        {
            var font = FaxTheme.SmallBold;
            var total = ActionPadX * 2;
            for (var i = 0; i < ActionDefs.Length; i++)
            {
                var def = ActionDefs[i];
                var textW = TextRenderer.MeasureText(def.Text, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.RightToLeft).Width;
                // icon (14) + gap (5) + side padding (18)
                def.MeasuredWidth = Math.Max(def.MinWidth, textW + 37);
                total += def.MeasuredWidth;
                if (i < ActionDefs.Length - 1)
                    total += ActionGap;
            }
            return total;
        }

        private static Rectangle[] ComputeButtonRects(Rectangle cellBounds)
        {
            var rects = new Rectangle[ActionDefs.Length];
            var totalButtonsW = 0;
            for (var i = 0; i < ActionDefs.Length; i++)
            {
                totalButtonsW += ActionDefs[i].MeasuredWidth;
                if (i < ActionDefs.Length - 1)
                    totalButtonsW += ActionGap;
            }

            var right = cellBounds.Right - Math.Max(ActionPadX, (cellBounds.Width - totalButtonsW) / 2);
            var y = cellBounds.Top + (cellBounds.Height - ActionButtonHeight) / 2;

            for (var i = 0; i < ActionDefs.Length; i++)
            {
                var w = ActionDefs[i].MeasuredWidth;
                rects[i] = new Rectangle(right - w, y, w, ActionButtonHeight);
                right -= w + ActionGap;
            }

            return rects;
        }

        private static UiButton MakeButton(string text, UiButtonVariant variant, int minWidth)
        {
            var btn = new UiButton
            {
                Text = text,
                Variant = variant,
                Height = FaxTheme.ControlHeight,
                Margin = new Padding(0, 22, FaxTheme.Space2, 0)
            };
            btn.FitWidth(minWidth, 32);
            return btn;
        }

        private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= _sources.Count)
                return;
            if (_grid.Columns[e.ColumnIndex].Name != "Actions")
                return;

            UiGridPaint.PaintRowBackground(_grid, e.Graphics, e.CellBounds, _grid.Rows[e.RowIndex].Selected, e.RowIndex % 2 == 1);

            var rects = ComputeButtonRects(e.CellBounds);
            for (var i = 0; i < ActionDefs.Length; i++)
            {
                var def = ActionDefs[i];
                var hovered = _hoverRow == e.RowIndex && _hoverAction == def.Action;
                PaintInlineActionButton(e.Graphics, rects[i], def, hovered);
            }

            using var pen = new Pen(FaxTheme.Border, 1f);
            e.Graphics.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right - 1, e.CellBounds.Bottom - 1);
            e.Handled = true;
        }

        private static void PaintInlineActionButton(Graphics g, Rectangle rect, ActionDef def, bool hovered)
        {
            Color back, fore, border;
            if (def.Action == RowAction.Delete)
            {
                back = hovered ? FaxTheme.Danger : FaxTheme.Surface;
                fore = hovered ? Color.White : FaxTheme.DangerText;
                border = hovered ? FaxTheme.Danger : FaxTheme.DangerBorder;
            }
            else
            {
                back = hovered ? FaxTheme.PrimarySoft : FaxTheme.Surface;
                fore = hovered ? FaxTheme.Primary : FaxTheme.Foreground;
                border = hovered ? FaxTheme.Primary : FaxTheme.BorderStrong;
            }

            var prevSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = FaxTheme.CreateRoundedRect(rect, 7))
            {
                using var fill = new SolidBrush(back);
                g.FillPath(fill, path);
                using var pen = new Pen(border, 1f);
                g.DrawPath(pen, path);
            }
            g.SmoothingMode = prevSmooth;

            var font = FaxTheme.SmallBold;
            const int iconBox = 14;
            const int gap = 5;
            var textW = TextRenderer.MeasureText(def.Text, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.RightToLeft).Width;
            var contentW = iconBox + gap + textW;
            var startRight = rect.Right - Math.Max(6, (rect.Width - contentW) / 2);

            var iconRect = new Rectangle(startRight - iconBox, rect.Top, iconBox, rect.Height);
            UiIcons.DrawGlyph(g, def.Glyph, 9f, iconRect, fore);

            var textRect = new Rectangle(rect.Left + 4, rect.Top, Math.Max(1, iconRect.Left - gap - (rect.Left + 4)), rect.Height);
            TextRenderer.DrawText(
                g,
                def.Text,
                font,
                textRect,
                fore,
                TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private RowAction HitTestAction(int rowIndex, Point mouseInCell, Rectangle cellBounds)
        {
            if (rowIndex < 0 || rowIndex >= _sources.Count)
                return RowAction.None;

            var pt = new Point(cellBounds.Left + mouseInCell.X, cellBounds.Top + mouseInCell.Y);
            var rects = ComputeButtonRects(cellBounds);
            for (var i = 0; i < rects.Length; i++)
            {
                if (rects[i].Contains(pt))
                    return ActionDefs[i].Action;
            }
            return RowAction.None;
        }

        private void Grid_CellMouseMove(object? sender, DataGridViewCellMouseEventArgs e)
        {
            var nextRow = -1;
            var nextAction = RowAction.None;

            if (e.RowIndex >= 0 && e.RowIndex < _sources.Count && e.ColumnIndex == _actionsCol.Index)
            {
                var cellBounds = _grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
                var hit = HitTestAction(e.RowIndex, e.Location, cellBounds);
                if (hit != RowAction.None)
                {
                    nextRow = e.RowIndex;
                    nextAction = hit;
                }
            }

            if (nextRow != _hoverRow || nextAction != _hoverAction)
            {
                var oldRow = _hoverRow;
                _hoverRow = nextRow;
                _hoverAction = nextAction;
                _grid.Cursor = nextAction != RowAction.None ? Cursors.Hand : Cursors.Default;
                if (oldRow >= 0 && oldRow < _grid.Rows.Count)
                    _grid.InvalidateCell(_actionsCol.Index, oldRow);
                if (nextRow >= 0 && nextRow < _grid.Rows.Count)
                    _grid.InvalidateCell(_actionsCol.Index, nextRow);
            }
        }

        private void Grid_CellMouseLeave(object? sender, DataGridViewCellEventArgs e)
        {
            if (_hoverRow >= 0)
            {
                var oldRow = _hoverRow;
                _hoverRow = -1;
                _hoverAction = RowAction.None;
                _grid.Cursor = Cursors.Default;
                if (oldRow < _grid.Rows.Count)
                    _grid.InvalidateCell(_actionsCol.Index, oldRow);
            }
        }

        private async void Grid_CellMouseClick(object? sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.RowIndex < 0 || e.RowIndex >= _sources.Count || e.ColumnIndex != _actionsCol.Index)
                return;

            var cellBounds = _grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
            var action = HitTestAction(e.RowIndex, e.Location, cellBounds);
            if (action == RowAction.None)
                return;

            var src = _sources[e.RowIndex];
            switch (action)
            {
                case RowAction.Edit:
                    await RenameAsync(src);
                    break;
                case RowAction.Delete:
                    await DeleteAsync(src);
                    break;
            }
        }

        private async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                var list = await _services.Sources.ListAsync(ct);
                _sources.Clear();
                _sources.AddRange(list);
                _hoverRow = -1;
                _hoverAction = RowAction.None;
                _grid.Rows.Clear();
                foreach (var s in _sources)
                    _grid.Rows.Add(s.Name, string.Empty);
                _grid.ClearSelection();
                _grid.CurrentCell = null;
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

        private async Task RenameAsync(Source src)
        {
            using var dlg = new RenameSourceDialog(src.Name);
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            var newName = dlg.SourceName;
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Sources.RenameAsync(src.Id, newName, ct);
                await LoadAsync();
                UiToast.ShowToast(this, "تم تعديل الاسم.");
            });
        }

        private async Task DeleteAsync(Source src)
        {
            if (!UiConfirmDialog.Show(this, "حذف جهة الوارد", $"حذف '{src.Name}' من القائمة؟ ستحتفظ الفاكسات القديمة بالاسم.", danger: true))
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Sources.DeleteAsync(src.Id, ct);
                await LoadAsync();
                UiToast.ShowToast(this, "تم حذف جهة الوارد.");
            });
        }

        private sealed class RenameSourceDialog : FaxForm
        {
            private readonly UiInput _nameInput;

            public RenameSourceDialog(string currentName)
            {
                Text = "تعديل اسم جهة الوارد";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = false;
                ApplyDialogBounds(null, 460, 260);

                _nameInput = new UiInput { Text = currentName, AccessibleName = "اسم جهة الوارد" };

                var card = new UiCard
                {
                    Dock = DockStyle.Fill,
                    Padding = new Padding(20)
                };

                var field = new UiField("اسم جهة الوارد", _nameInput)
                {
                    Dock = DockStyle.Top,
                    Height = 88
                };

                var footer = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom,
                    Height = 48,
                    FlowDirection = FlowDirection.LeftToRight,
                    BackColor = Color.Transparent,
                    Padding = new Padding(0)
                };

                var saveBtn = new UiButton
                {
                    Text = "حفظ",
                    Variant = UiButtonVariant.Primary,
                    Height = FaxTheme.ControlHeight,
                    Margin = new Padding(0, 4, FaxTheme.Space2, 0)
                };
                saveBtn.FitWidth(110, 28);

                var cancelBtn = new UiButton
                {
                    Text = "إلغاء",
                    Variant = UiButtonVariant.Outline,
                    Height = FaxTheme.ControlHeight,
                    Margin = new Padding(0, 4, 0, 0)
                };
                cancelBtn.FitWidth(100, 28);

                saveBtn.Click += (_, _) =>
                {
                    if (string.IsNullOrWhiteSpace(_nameInput.Text))
                    {
                        UiDialog.ShowWarning(this, "اسم جهة الوارد", "أدخل اسم جهة الوارد أولاً.");
                        _nameInput.FocusInput();
                        return;
                    }
                    DialogResult = DialogResult.OK;
                    Close();
                };
                cancelBtn.Click += (_, _) =>
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                };

                footer.Controls.Add(saveBtn);
                footer.Controls.Add(cancelBtn);
                card.Controls.Add(field);
                card.Controls.Add(footer);
                Controls.Add(card);

                AcceptButton = saveBtn;
                CancelButton = cancelBtn;
                Shown += (_, _) => _nameInput.FocusInput();
            }

            public string SourceName => _nameInput.Text.Trim();
        }
    }
}
