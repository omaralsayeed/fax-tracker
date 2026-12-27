using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Data;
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
            _services = services;
            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Background;

            var header = new UiSectionHeader
            {
                Title = "سجل التدقيق",
                Subtitle = "سجل غير قابل للتعديل أو الحذف لجميع العمليات على النظام"
            };

            var filterCard = new UiCard { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };

            _useFrom = new UiCheckBox { Text = "من:", Margin = new Padding(4, 10, 2, 4) };
            _fromPicker = new UiDatePicker { Width = 125, Enabled = false, Margin = new Padding(2, 4, 6, 4) };
            _useFrom.CheckedChanged += (_, _) => _fromPicker.Enabled = _useFrom.Checked;

            _useTo = new UiCheckBox { Text = "إلى:", Margin = new Padding(4, 10, 2, 4) };
            _toPicker = new UiDatePicker { Width = 125, Enabled = false, Margin = new Padding(2, 4, 6, 4) };
            _useTo.CheckedChanged += (_, _) => _toPicker.Enabled = _useTo.Checked;

            _actorInput = new UiInput { Width = 140, AccessibleName = "المستخدم", Margin = new Padding(4) };
            _registryInput = new UiInput { Width = 150, AccessibleName = "رقم القيد", Margin = new Padding(4) };

            _actionCombo = new UiComboBox { Width = 160, Margin = new Padding(4) };
            _actionCombo.Items.Add("كل الإجراءات");
            foreach (AuditAction action in Enum.GetValues(typeof(AuditAction)))
                _actionCombo.Items.Add(action.ToString());
            _actionCombo.SelectedIndex = 0;

            var searchBtn = new UiButton { Text = "بحث", Variant = UiButtonVariant.Primary, Width = 96, Margin = new Padding(4) };
            searchBtn.Click += async (_, _) => { _page = 1; await LoadAsync(); };

            flow.Controls.Add(_useFrom);
            flow.Controls.Add(_fromPicker);
            flow.Controls.Add(_useTo);
            flow.Controls.Add(_toPicker);
            flow.Controls.Add(Wrap("المستخدم", _actorInput));
            flow.Controls.Add(Wrap("رقم القيد", _registryInput));
            flow.Controls.Add(Wrap("الإجراء", _actionCombo));
            flow.Controls.Add(searchBtn);
            filterCard.Controls.Add(flow);

            var gridCard = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(FaxTheme.Space2) };
            _grid = new UiDataGrid();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "At", HeaderText = "الوقت", FillWeight = 16 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Actor", HeaderText = "المستخدم", FillWeight = 12 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Machine", HeaderText = "الجهاز", FillWeight = 14 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Action", HeaderText = "الإجراء", FillWeight = 12 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Entity", HeaderText = "الكيان", FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "EntityId", HeaderText = "المعرف", FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Details", HeaderText = "التفاصيل", FillWeight = 28 });
            _grid.CellFormatting += OnCellFormatting;

            _pagination = new UiPagination();
            _pagination.PageChanged += async (_, p) => { _page = p; await LoadAsync(); };

            _emptyState = new UiEmptyState { Visible = false, Title = "لا توجد سجلات مطابقة" };

            gridCard.Controls.Add(_grid);
            gridCard.Controls.Add(_emptyState);
            gridCard.Controls.Add(_pagination);

            Controls.Add(gridCard);
            Controls.Add(filterCard);
            Controls.Add(header);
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

                _pagination.UpdateState(_page, result.TotalCount, AuditRepository.PageSize);
                _grid.Visible = result.Items.Count > 0;
                _emptyState.Visible = result.Items.Count == 0;
            });
        }

        private void OnCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Action")
                return;

            var text = e.Value?.ToString();
            if (!Enum.TryParse<AuditAction>(text, out var action))
                return;

            var status = action switch
            {
                AuditAction.FaxDelete or AuditAction.FaxPurge or AuditAction.AttachmentRemove => SemanticStatus.Overdue,
                AuditAction.Login or AuditAction.FirstView or AuditAction.Download or AuditAction.Print or AuditAction.Export => SemanticStatus.Seen,
                AuditAction.Delivery or AuditAction.Presented => SemanticStatus.Delivered,
                _ => SemanticStatus.Archived
            };

            var st = FaxTheme.Status(status);
            e.CellStyle.BackColor = st.BackColor;
            e.CellStyle.ForeColor = st.ForeColor;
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
