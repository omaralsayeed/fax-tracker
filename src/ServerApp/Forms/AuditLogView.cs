using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Api;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class AuditLogView : UserControl
    {
        private readonly ServerServices _services;
        private readonly UiCheckBox _useFrom;
        private readonly UiDatePicker _fromPicker;
        private readonly UiCheckBox _useTo;
        private readonly UiDatePicker _toPicker;
        private readonly UiInput _actorInput;
        private readonly UiComboBox _actionCombo;
        private readonly UiInput _registryInput;
        private readonly UiDataGrid _grid;
        private readonly UiPagination _pagination;
        private readonly UiEmptyState _emptyState;
        private int _page = 1;

        public AuditLogView(ServerServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Background;

            var header = new UiSectionHeader
            {
                Title = "سجل التدقيق",
                Subtitle = "سجل غير قابل للتعديل أو الحذف لجميع العمليات على النظام"
            };

            _useFrom = new UiCheckBox
            {
                Text = "تفعيل",
                AutoSize = true,
                Margin = new Padding(0, 8, FaxTheme.Space2, 0),
                AccessibleName = "تفعيل تاريخ البداية"
            };
            _fromPicker = new UiDatePicker { Width = 128, Enabled = false, Margin = new Padding(0) };
            _useFrom.CheckedChanged += (_, _) => _fromPicker.Enabled = _useFrom.Checked;

            _useTo = new UiCheckBox
            {
                Text = "تفعيل",
                AutoSize = true,
                Margin = new Padding(0, 8, FaxTheme.Space2, 0),
                AccessibleName = "تفعيل تاريخ النهاية"
            };
            _toPicker = new UiDatePicker { Width = 128, Enabled = false, Margin = new Padding(0) };
            _useTo.CheckedChanged += (_, _) => _toPicker.Enabled = _useTo.Checked;

            var fromRow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Height = FaxTheme.ControlHeight,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            fromRow.Controls.Add(_useFrom);
            fromRow.Controls.Add(_fromPicker);

            var toRow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Height = FaxTheme.ControlHeight,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            toRow.Controls.Add(_useTo);
            toRow.Controls.Add(_toPicker);

            _actorInput = new UiInput { AccessibleName = "المستخدم" };
            _registryInput = new UiInput { AccessibleName = "رقم القيد" };

            _actionCombo = new UiComboBox { AccessibleName = "الإجراء" };
            _actionCombo.Items.Add("كل الإجراءات");
            foreach (AuditAction action in Enum.GetValues(typeof(AuditAction)))
                _actionCombo.Items.Add(action.ToString());
            _actionCombo.SelectedIndex = 0;

            var searchBtn = new UiButton
            {
                Text = "بحث",
                Variant = UiButtonVariant.Primary,
                Height = FaxTheme.ControlHeight,
                Margin = new Padding(0, 22, 0, 0)
            };
            searchBtn.FitWidth(112, 28);
            searchBtn.Click += async (_, _) => { _page = 1; await LoadAsync(); };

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
            flow.Controls.Add(MakeField("من تاريخ", fromRow, 212));
            flow.Controls.Add(MakeField("إلى تاريخ", toRow, 212));
            flow.Controls.Add(MakeField("المستخدم", _actorInput, 142));
            flow.Controls.Add(MakeField("رقم القيد", _registryInput, 142));
            flow.Controls.Add(MakeField("الإجراء", _actionCombo, 172));
            flow.Controls.Add(searchBtn);

            var filterCard = new UiCard
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 0, 0, FaxTheme.Space3),
                Padding = new Padding(16, 12, 16, 12)
            };
            filterCard.Controls.Add(flow);

            var gridCard = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(FaxTheme.Space2) };
            _grid = new UiDataGrid();
            _grid.Columns.Add(CreateFillColumn("At", "الوقت", 16, 146));
            _grid.Columns.Add(CreateFillColumn("Actor", "المستخدم", 12, 96));
            _grid.Columns.Add(CreateFillColumn("Machine", "الجهاز", 14, 108));
            _grid.Columns.Add(CreateFillColumn("Action", "الإجراء", 12, 96));
            _grid.Columns.Add(CreateFillColumn("Entity", "الكيان", 10, 78));
            _grid.Columns.Add(CreateFillColumn("EntityId", "المعرف", 8, 62));
            _grid.Columns.Add(CreateFillColumn("Details", "التفاصيل", 28, 160));
            _grid.CellPainting += OnCellPainting;

            _pagination = new UiPagination();
            _pagination.PageChanged += async (_, p) => { _page = p; await LoadAsync(); };

            _emptyState = new UiEmptyState
            {
                Visible = false,
                Title = "لا توجد سجلات مطابقة",
                Subtitle = "جرّب توسيع نطاق التاريخ أو تغيير عوامل التصفية."
            };

            gridCard.Controls.Add(_grid);
            gridCard.Controls.Add(_emptyState);
            gridCard.Controls.Add(_pagination);

            Controls.Add(gridCard);
            Controls.Add(filterCard);
            Controls.Add(header);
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

        public async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                AuditAction? action = _actionCombo.SelectedIndex > 0
                    ? (AuditAction)Enum.Parse(typeof(AuditAction), _actionCombo.SelectedItem.ToString())
                    : null;

                var result = await _services.Audit.SearchAsync(
                    _useFrom.Checked ? _fromPicker.Value.Date : null,
                    _useTo.Checked ? _toPicker.Value.Date : null,
                    string.IsNullOrWhiteSpace(_actorInput.Text) ? null : _actorInput.Text.Trim(),
                    action,
                    string.IsNullOrWhiteSpace(_registryInput.Text) ? null : _registryInput.Text.Trim(),
                    _page,
                    ct);

                _grid.Rows.Clear();
                foreach (var item in result.Items)
                {
                    _grid.Rows.Add(
                        item.At.ToString("yyyy-MM-dd HH:mm:ss"),
                        item.Actor,
                        item.MachineName,
                        item.Action.ToString(),
                        item.Entity,
                        item.EntityId?.ToString() ?? "—",
                        item.Details ?? string.Empty);
                }

                _pagination.UpdateState(_page, result.TotalCount, FaxTrackerApiClient.PageSize);
                _grid.Visible = result.Items.Count > 0;
                _emptyState.Visible = result.Items.Count == 0;
            });
        }

        private void OnCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Action")
                return;

            var text = e.Value?.ToString();
            if (!Enum.TryParse<AuditAction>(text, out var action))
                return;

            var selected = _grid.Rows[e.RowIndex].Selected;
            var alternate = e.RowIndex % 2 == 1;
            UiGridPaint.PaintRowBackground(_grid, e.Graphics, e.CellBounds, selected, alternate);

            var status = action switch
            {
                AuditAction.FaxDelete or AuditAction.FaxPurge or AuditAction.AttachmentRemove => SemanticStatus.Overdue,
                AuditAction.Login or AuditAction.FirstView or AuditAction.Download or AuditAction.Print or AuditAction.Export => SemanticStatus.Seen,
                AuditAction.Delivery or AuditAction.Presented => SemanticStatus.Delivered,
                _ => SemanticStatus.Archived
            };

            UiGridPaint.PaintPill(e.Graphics, e.CellBounds, text ?? "—", status);

            using var pen = new Pen(FaxTheme.Border, 1f);
            e.Graphics.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right - 1, e.CellBounds.Bottom - 1);
            e.Handled = true;
        }
    }
}
