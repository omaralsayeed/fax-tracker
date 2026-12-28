using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui
{
    public enum FaxRowActionKind
    {
        View,
        Archive,
        Deliver,
        Restore,
        Purge
    }

    public sealed class FaxGrid : Panel
    {
        private readonly UiDataGrid _grid;
        private readonly UiPagination _pagination;
        private readonly UiEmptyState _emptyState;
        private readonly UiSkeleton _skeleton;
        private readonly DataGridViewCheckBoxColumn _selectCol;
        private readonly DataGridViewButtonColumn _action1Col;
        private readonly DataGridViewButtonColumn _action2Col;
        private readonly DataGridViewButtonColumn _action3Col;
        private readonly Dictionary<int, FaxRow> _rowsByRowIndex = new Dictionary<int, FaxRow>();
        private bool _suppressSelectionEvents;

        private int _hoverRow = -1;
        private int _hoverColumn = -1;

        public FaxGrid()
        {
            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Surface;

            _grid = new UiDataGrid();
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            _grid.RowTemplate.Height = 52;
            _grid.Resize += (_, _) => ApplyColumnWidths();
            _grid.SizeChanged += (_, _) => ApplyColumnWidths();
            _selectCol = new DataGridViewCheckBoxColumn
            {
                Name = "Selected",
                HeaderText = string.Empty,
                Width = 44,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Resizable = DataGridViewTriState.False,
                ReadOnly = false,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            _selectCol.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            _grid.Columns.Add(_selectCol);
            _grid.Columns.Add(CreateTextColumn("RegistryNo", "رقم القيد", 126));
            var subjectCol = CreateTextColumn("Subject", "الموضوع", 0, fillWeight: 100, minimumWidth: 120);
            subjectCol.DefaultCellStyle = new DataGridViewCellStyle
            {
                WrapMode = DataGridViewTriState.True,
                Alignment = DataGridViewContentAlignment.MiddleLeft
            };
            _grid.Columns.Add(subjectCol);
            _grid.Columns.Add(CreateTextColumn("SourceName", "جهة الوارد", 140));
            _grid.Columns.Add(CreateTextColumn("BranchNames", "الأفرع", 150));
            _grid.Columns.Add(CreateTextColumn("DeliveryStatus", "التسليم", 96));
            _grid.Columns.Add(CreateTextColumn("SeenStatus", "المشاهدة", 96));
            _grid.Columns.Add(CreateTextColumn("CreatedAt", "التاريخ", 130));

            _action1Col = CreateButtonColumn("Action1");
            _action2Col = CreateButtonColumn("Action2");
            _action3Col = CreateButtonColumn("Action3");
            _grid.Columns.Add(_action1Col);
            _grid.Columns.Add(_action2Col);
            _grid.Columns.Add(_action3Col);

            _grid.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell)
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _grid.CellValueChanged += OnCellValueChanged;
            _grid.CellContentClick += OnCellContentClick;
            _grid.CellDoubleClick += OnCellDoubleClick;
            _grid.CellPainting += OnCellPainting;
            _grid.CellMouseEnter += OnCellMouseEnter;
            _grid.CellMouseLeave += OnCellMouseLeave;

            _pagination = new UiPagination();
            _pagination.PageChanged += (_, page) => PageChanged?.Invoke(this, page);

            _emptyState = new UiEmptyState
            {
                Visible = false,
                Title = "لا توجد فاكسات للعرض",
                Subtitle = "جرّب تعديل معايير البحث أو مسح الفلاتر."
            };
            _skeleton = new UiSkeleton { Visible = false, Dock = DockStyle.Fill };

            Controls.Add(_grid);
            Controls.Add(_emptyState);
            Controls.Add(_skeleton);
            Controls.Add(_pagination);
        }

        public event EventHandler<(int FaxId, bool Selected)>? SelectionToggled;
        public event EventHandler<(FaxRow Row, FaxRowActionKind Action)>? RowActionClicked;
        public event EventHandler<FaxRow>? RowDoubleClicked;
        public event EventHandler<int>? PageChanged;

        public FaxRowActionKind Action1Kind { get; set; } = FaxRowActionKind.View;
        public FaxRowActionKind Action2Kind { get; set; } = FaxRowActionKind.Archive;
        public FaxRowActionKind Action3Kind { get; set; } = FaxRowActionKind.Deliver;

        public Func<FaxRow, bool>? Action1Available { get; set; }
        public Func<FaxRow, bool>? Action2Available { get; set; }
        public Func<FaxRow, bool>? Action3Available { get; set; }

        public bool ShowSelection
        {
            get => _selectCol.Visible;
            set
            {
                _selectCol.Visible = value;
                ApplyColumnWidths();
            }
        }

        private bool _compactColumns;

        private void ApplyColumnWidths()
        {
            if (_grid == null || _grid.Columns.Count < 8)
                return;


            var selectWidth = _selectCol.Visible ? 42 : 0;
            _selectCol.Width = Math.Max(1, selectWidth);

            var registry = _grid.Columns["RegistryNo"];
            var subject = _grid.Columns["Subject"];
            var source = _grid.Columns["SourceName"];
            var branch = _grid.Columns["BranchNames"];
            var delivery = _grid.Columns["DeliveryStatus"];
            var seen = _grid.Columns["SeenStatus"];
            var date = _grid.Columns["CreatedAt"];

            registry.Width = _compactColumns ? 112 : 122;
            delivery.Width = 92;
            seen.Width = 92;
            date.Width = 154;
            source.Width = 112;
            branch.Width = 132;

            var actionWidth = 0;
            foreach (var col in new[] { _action1Col, _action2Col, _action3Col })
            {
                if (col.Visible)
                    actionWidth += col.Width;
            }

            var fixedWidth = selectWidth + registry.Width + delivery.Width + date.Width + actionWidth
                + (_compactColumns ? 0 : source.Width + branch.Width + seen.Width)
                + 2;

            var available = _grid.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            subject.Width = Math.Max(150, available - fixedWidth);
        }

        public void ConfigureActions(
            (FaxRowActionKind Kind, string Text, bool Visible) action1,
            (FaxRowActionKind Kind, string Text, bool Visible) action2,
            (FaxRowActionKind Kind, string Text, bool Visible) action3)
        {
            ConfigureAction(_action1Col, action1, kind => Action1Kind = kind);
            ConfigureAction(_action2Col, action2, kind => Action2Kind = kind);
            ConfigureAction(_action3Col, action3, kind => Action3Kind = kind);
            ApplyColumnWidths();
        }

        private static void ConfigureAction(
            DataGridViewButtonColumn column,
            (FaxRowActionKind Kind, string Text, bool Visible) action,
            Action<FaxRowActionKind> setKind)
        {
            setKind(action.Kind);
            column.Text = action.Text;
            column.Visible = action.Visible;
            if (action.Visible)
            {
                var measured = TextRenderer.MeasureText(action.Text, FaxTheme.SmallBold).Width;
                column.Width = Math.Max(58, Math.Min(104, measured + 26));
            }
        }

        public void SetCompactColumns(bool compact)
        {
            _compactColumns = compact;
            _grid.Columns["SourceName"].Visible = !compact;
            _grid.Columns["SeenStatus"].Visible = !compact;
            _grid.Columns["BranchNames"].Visible = !compact;
            ApplyColumnWidths();
        }

        public void SetLoading(bool loading)
        {
            _skeleton.Visible = loading;
            _grid.Visible = !loading && _rowsByRowIndex.Count > 0;
            _emptyState.Visible = !loading && _rowsByRowIndex.Count == 0;
        }

        public void Bind(IReadOnlyList<FaxRow> rows, int page, int totalCount, IReadOnlyCollection<int> selectedIds)
        {
            _suppressSelectionEvents = true;
            try
            {
                _grid.Rows.Clear();
                _rowsByRowIndex.Clear();
                _hoverRow = -1;
                _hoverColumn = -1;

                var selectedSet = selectedIds is HashSet<int> hs ? hs : new HashSet<int>(selectedIds);

                foreach (var row in rows)
                {
                    var idx = _grid.Rows.Add(
                        selectedSet.Contains(row.Id),
                        row.RegistryNo,
                        row.Subject,
                        row.SourceName,
                        row.BranchNames,
                        $"{row.DeliveredCount}/{row.RecipientCount}",
                        $"{row.SeenCount}/{row.RecipientCount}",
                        row.CreatedAt.ToString("yyyy-MM-dd HH:mm"));

                    _rowsByRowIndex[idx] = row;
                }

                _pagination.UpdateState(page, totalCount, 50);
                _skeleton.Visible = false;
                _grid.Visible = rows.Count > 0;
                _emptyState.Visible = rows.Count == 0;
            }
            finally
            {
                _suppressSelectionEvents = false;
            }
        }

        private void OnCellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            if (_suppressSelectionEvents || e.RowIndex < 0 || e.ColumnIndex != _selectCol.Index)
                return;

            if (_rowsByRowIndex.TryGetValue(e.RowIndex, out var row))
            {
                var isChecked = Convert.ToBoolean(_grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value ?? false);
                SelectionToggled?.Invoke(this, (row.Id, isChecked));
            }
        }

        private void OnCellContentClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || !_rowsByRowIndex.TryGetValue(e.RowIndex, out var row))
                return;

            if (e.ColumnIndex == _action1Col.Index)
            {
                if (IsAvailable(row, Action1Available))
                    RowActionClicked?.Invoke(this, (row, Action1Kind));
            }
            else if (e.ColumnIndex == _action2Col.Index)
            {
                if (IsAvailable(row, Action2Available))
                    RowActionClicked?.Invoke(this, (row, Action2Kind));
            }
            else if (e.ColumnIndex == _action3Col.Index)
            {
                if (IsAvailable(row, Action3Available))
                    RowActionClicked?.Invoke(this, (row, Action3Kind));
            }
        }

        private void OnCellDoubleClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex == _selectCol.Index || IsActionColumn(e.ColumnIndex))
                return;

            if (_rowsByRowIndex.TryGetValue(e.RowIndex, out var row))
                RowDoubleClicked?.Invoke(this, row);
        }

        private void OnCellMouseEnter(object? sender, DataGridViewCellEventArgs e)
        {
            if (_hoverRow == e.RowIndex && _hoverColumn == e.ColumnIndex)
                return;

            InvalidateCell(_hoverRow, _hoverColumn);
            _hoverRow = e.RowIndex;
            _hoverColumn = e.ColumnIndex;
            if (IsActionColumn(_hoverColumn) || _hoverColumn == _selectCol.Index)
                InvalidateCell(_hoverRow, _hoverColumn);
        }

        private void OnCellMouseLeave(object? sender, DataGridViewCellEventArgs e)
        {
            if (_hoverRow >= 0 || _hoverColumn >= 0)
            {
                var oldRow = _hoverRow;
                var oldColumn = _hoverColumn;
                _hoverRow = -1;
                _hoverColumn = -1;
                InvalidateCell(oldRow, oldColumn);
            }
        }

        private void InvalidateCell(int rowIndex, int columnIndex)
        {
            if (rowIndex >= 0 && rowIndex < _grid.Rows.Count && columnIndex >= 0 && columnIndex < _grid.Columns.Count)
                _grid.InvalidateCell(columnIndex, rowIndex);
        }

        private bool IsActionColumn(int columnIndex) =>
            columnIndex == _action1Col.Index || columnIndex == _action2Col.Index || columnIndex == _action3Col.Index;

        private static bool IsAvailable(FaxRow row, Func<FaxRow, bool>? predicate) =>
            predicate == null || predicate(row);

        private void OnCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || !_rowsByRowIndex.TryGetValue(e.RowIndex, out var row))
                return;

            var column = _grid.Columns[e.ColumnIndex];
            var bounds = e.CellBounds;
            var selected = _grid.Rows[e.RowIndex].Selected;
            var alternate = e.RowIndex % 2 == 1;

            if (column.Name == "Selected")
            {
                UiGridPaint.PaintRowBackground(_grid, e.Graphics, bounds, selected, alternate);
                PaintCheckBox(e.Graphics, bounds, Convert.ToBoolean(e.Value ?? false), _hoverRow == e.RowIndex);
                PaintCellDivider(e.Graphics, bounds);
                e.Handled = true;
                return;
            }

            if (IsActionColumn(e.ColumnIndex))
            {
                UiGridPaint.PaintRowBackground(_grid, e.Graphics, bounds, selected, alternate);
                var kind = e.ColumnIndex == _action1Col.Index
                    ? Action1Kind
                    : e.ColumnIndex == _action2Col.Index ? Action2Kind : Action3Kind;
                var available = e.ColumnIndex == _action1Col.Index
                    ? IsAvailable(row, Action1Available)
                    : e.ColumnIndex == _action2Col.Index
                        ? IsAvailable(row, Action2Available)
                        : IsAvailable(row, Action3Available);

                var actionText = (column as DataGridViewButtonColumn)?.Text ?? string.Empty;
                if (available && !string.IsNullOrWhiteSpace(actionText))
                {
                    var hovered = _hoverRow == e.RowIndex && _hoverColumn == e.ColumnIndex;
                    PaintActionButton(e.Graphics, bounds, actionText, kind, hovered);
                }
                PaintCellDivider(e.Graphics, bounds);
                e.Handled = true;
                return;
            }

            if (column.Name == "DeliveryStatus")
            {
                UiGridPaint.PaintRowBackground(_grid, e.Graphics, bounds, selected, alternate);
                var full = row.RecipientCount > 0 && row.DeliveredCount >= row.RecipientCount;
                var partial = row.DeliveredCount > 0;
                var status = full
                    ? SemanticStatus.Delivered
                    : partial ? SemanticStatus.Pending : SemanticStatus.Neutral;
                UiGridPaint.PaintPill(e.Graphics, bounds, Convert.ToString(e.Value) ?? string.Empty, status);
                PaintCellDivider(e.Graphics, bounds);
                e.Handled = true;
                return;
            }

            if (column.Name == "SeenStatus")
            {
                UiGridPaint.PaintRowBackground(_grid, e.Graphics, bounds, selected, alternate);
                var full = row.RecipientCount > 0 && row.SeenCount >= row.RecipientCount;
                var status = full ? SemanticStatus.Seen : SemanticStatus.Neutral;
                UiGridPaint.PaintPill(e.Graphics, bounds, Convert.ToString(e.Value) ?? string.Empty, status);
                PaintCellDivider(e.Graphics, bounds);
                e.Handled = true;
                return;
            }
        }

        private static void PaintCellDivider(Graphics g, Rectangle bounds)
        {
            using var pen = new Pen(FaxTheme.Border, 1f);
            g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right - 1, bounds.Bottom - 1);
        }

        private static void PaintCheckBox(Graphics g, Rectangle bounds, bool isChecked, bool hovered)
        {
            const int size = 18;
            var rect = new Rectangle(
                bounds.Left + (bounds.Width - size) / 2,
                bounds.Top + (bounds.Height - size) / 2,
                size,
                size);

            var previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (isChecked)
            {
                using var path = FaxTheme.CreateRoundedRect(rect, 5);
                using var fill = new SolidBrush(FaxTheme.Primary);
                g.FillPath(fill, path);
                using var checkPen = new Pen(Color.White, 2f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawLines(checkPen, new[]
                {
                    new Point(rect.Left + 4, rect.Top + 9),
                    new Point(rect.Left + 7, rect.Top + 12),
                    new Point(rect.Left + 14, rect.Top + 5)
                });
            }
            else
            {
                using var path = FaxTheme.CreateRoundedRect(rect, 5);
                using var fill = new SolidBrush(FaxTheme.Surface);
                g.FillPath(fill, path);
                using var pen = new Pen(hovered ? FaxTheme.Primary : FaxTheme.BorderStrong, 1.5f);
                g.DrawPath(pen, path);
            }

            g.SmoothingMode = previous;
        }

        private static void PaintActionButton(Graphics g, Rectangle cellBounds, string text, FaxRowActionKind kind, bool hovered)
        {
            var font = FaxTheme.SmallBold;
            var measured = TextRenderer.MeasureText(text, font).Width;
            var width = Math.Min(Math.Max(52, cellBounds.Width - 12), Math.Max(50, measured + 20));
            var height = 28;
            var rect = new Rectangle(
                cellBounds.Left + (cellBounds.Width - width) / 2,
                cellBounds.Top + (cellBounds.Height - height) / 2,
                width,
                height);

            Color back, fore, border;
            switch (kind)
            {
                case FaxRowActionKind.Deliver:
                    back = hovered ? FaxTheme.PrimaryHover : FaxTheme.Primary;
                    fore = Color.White;
                    border = back;
                    break;
                case FaxRowActionKind.Archive:
                    back = hovered ? FaxTheme.WarningSoft : FaxTheme.Surface;
                    fore = hovered ? FaxTheme.Warning : FaxTheme.MutedForeground;
                    border = hovered ? FaxTheme.Warning : FaxTheme.BorderStrong;
                    break;
                case FaxRowActionKind.Restore:
                    back = hovered ? FaxTheme.Success : FaxTheme.SuccessSoft;
                    fore = hovered ? Color.White : FaxTheme.Success;
                    border = hovered ? FaxTheme.Success : Color.FromArgb(167, 243, 208);
                    break;
                case FaxRowActionKind.Purge:
                    back = hovered ? FaxTheme.Danger : FaxTheme.DangerSoft;
                    fore = hovered ? Color.White : FaxTheme.Danger;
                    border = hovered ? FaxTheme.Danger : Color.FromArgb(254, 202, 202);
                    break;
                default:
                    back = hovered ? FaxTheme.PrimarySoft : FaxTheme.Surface;
                    fore = hovered ? FaxTheme.Primary : FaxTheme.Foreground;
                    border = hovered ? FaxTheme.Primary : FaxTheme.BorderStrong;
                    break;
            }

            var previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = FaxTheme.CreateRoundedRect(rect, 7))
            {
                using var fill = new SolidBrush(back);
                g.FillPath(fill, path);
                using var pen = new Pen(border, 1f);
                g.DrawPath(pen, path);
            }
            g.SmoothingMode = previous;

            TextRenderer.DrawText(
                g,
                text,
                font,
                rect,
                fore,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.RightToLeft |
                TextFormatFlags.NoPrefix);
        }

        private static DataGridViewTextBoxColumn CreateTextColumn(
            string name,
            string header,
            int width,
            int fillWeight = 0,
            int minimumWidth = 40)
        {
            var column = new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                Resizable = DataGridViewTriState.False
            };

            if (fillWeight > 0)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                column.FillWeight = fillWeight;
                column.MinimumWidth = minimumWidth;
            }
            else
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                column.Width = width;
            }

            return column;
        }

        private static DataGridViewButtonColumn CreateButtonColumn(string name) => new DataGridViewButtonColumn
        {
            Name = name,
            HeaderText = string.Empty,
            Text = string.Empty,
            UseColumnTextForButtonValue = true,
            Width = 68,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Resizable = DataGridViewTriState.False,
            FlatStyle = FlatStyle.Flat,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
    }
}








