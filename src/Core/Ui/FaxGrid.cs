using System;
using System.Collections.Generic;
using System.Drawing;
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

        public FaxGrid()
        {
            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Surface;

            _grid = new UiDataGrid();
            _selectCol = new DataGridViewCheckBoxColumn
            {
                Name = "Selected",
                HeaderText = "تحديد",
                Width = 56,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                ReadOnly = false
            };

            _grid.Columns.Add(_selectCol);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "RegistryNo", HeaderText = "رقم القيد", FillWeight = 14, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Subject", HeaderText = "الموضوع", FillWeight = 24, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SourceName", HeaderText = "جهة الوارد", FillWeight = 14, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "BranchNames", HeaderText = "الأفرع", FillWeight = 16, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DeliveryStatus", HeaderText = "التسليم", FillWeight = 11, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SeenStatus", HeaderText = "المشاهدة", FillWeight = 11, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PresentationStatus", HeaderText = "العرض", FillWeight = 10, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "CreatedAt", HeaderText = "التاريخ", FillWeight = 12, ReadOnly = true });

            _action1Col = CreateButtonColumn("Action1", "عرض");
            _action2Col = CreateButtonColumn("Action2", "أرشفة");
            _action3Col = CreateButtonColumn("Action3", "تسليم");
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
            _grid.CellFormatting += OnCellFormatting;

            _pagination = new UiPagination();
            _pagination.PageChanged += (_, page) => PageChanged?.Invoke(this, page);

            _emptyState = new UiEmptyState { Visible = false };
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

        public void ConfigureActions(
            (FaxRowActionKind Kind, string Text, bool Visible) action1,
            (FaxRowActionKind Kind, string Text, bool Visible) action2,
            (FaxRowActionKind Kind, string Text, bool Visible) action3)
        {
            Action1Kind = action1.Kind;
            _action1Col.Text = action1.Text;
            _action1Col.Visible = action1.Visible;

            Action2Kind = action2.Kind;
            _action2Col.Text = action2.Text;
            _action2Col.Visible = action2.Visible;

            Action3Kind = action3.Kind;
            _action3Col.Text = action3.Text;
            _action3Col.Visible = action3.Visible;
        }

        public void SetCompactColumns(bool compact)
        {
            _grid.Columns["SourceName"].Visible = !compact;
            _grid.Columns["SeenStatus"].Visible = !compact;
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

                var selectedSet = selectedIds is HashSet<int> hs ? hs : new HashSet<int>(selectedIds);

                foreach (var row in rows)
                {
                    var delivery = $"تم {row.DeliveredCount} من {row.RecipientCount}";
                    var seen = $"شوهد {row.SeenCount} من {row.RecipientCount}";
                    var pres = !row.ScheduledAt.HasValue
                        ? "—"
                        : row.PresentedAt.HasValue
                            ? "تم العرض"
                            : row.ScheduledAt.Value.ToString("MM/dd HH:mm");

                    var idx = _grid.Rows.Add(
                        selectedSet.Contains(row.Id),
                        row.RegistryNo,
                        row.Subject,
                        row.SourceName,
                        row.BranchNames,
                        delivery,
                        seen,
                        pres,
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
                RowActionClicked?.Invoke(this, (row, Action1Kind));
            else if (e.ColumnIndex == _action2Col.Index)
                RowActionClicked?.Invoke(this, (row, Action2Kind));
            else if (e.ColumnIndex == _action3Col.Index)
                RowActionClicked?.Invoke(this, (row, Action3Kind));
        }

        private void OnCellDoubleClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex != _selectCol.Index && _rowsByRowIndex.TryGetValue(e.RowIndex, out var row))
                RowDoubleClicked?.Invoke(this, row);
        }

        private void OnCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || !_rowsByRowIndex.TryGetValue(e.RowIndex, out var row))
                return;

            var colName = _grid.Columns[e.ColumnIndex].Name;
            if (colName == "DeliveryStatus")
            {
                var st = row.RecipientCount > 0 && row.DeliveredCount == row.RecipientCount
                    ? FaxTheme.Status(SemanticStatus.Delivered)
                    : FaxTheme.Status(SemanticStatus.Pending);
                e.CellStyle.BackColor = st.BackColor;
                e.CellStyle.ForeColor = st.ForeColor;
            }
            else if (colName == "SeenStatus")
            {
                var st = row.RecipientCount > 0 && row.SeenCount == row.RecipientCount
                    ? FaxTheme.Status(SemanticStatus.Seen)
                    : FaxTheme.Status(SemanticStatus.Archived);
                e.CellStyle.BackColor = st.BackColor;
                e.CellStyle.ForeColor = st.ForeColor;
            }
            else if (colName == "PresentationStatus" && row.ScheduledAt.HasValue)
            {
                var st = row.PresentedAt.HasValue
                    ? FaxTheme.Status(SemanticStatus.Delivered)
                    : FaxTheme.Status(SemanticStatus.PresentationDue);
                e.CellStyle.BackColor = st.BackColor;
                e.CellStyle.ForeColor = st.ForeColor;
            }
        }

        private static DataGridViewButtonColumn CreateButtonColumn(string name, string text) => new DataGridViewButtonColumn
        {
            Name = name,
            HeaderText = string.Empty,
            Text = text,
            UseColumnTextForButtonValue = true,
            Width = 72,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            FlatStyle = FlatStyle.Flat
        };
    }
}
