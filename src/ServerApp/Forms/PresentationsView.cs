using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using FaxTracker.Core.Services;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class PresentationsView : UserControl
    {
        private readonly ServerServices _services;
        private readonly UiTabs _tabs;
        private readonly UiDataGrid _grid;
        private readonly UiPagination _pagination;
        private readonly UiEmptyState _emptyState;
        private readonly System.Windows.Forms.Timer _tickTimer;
        private readonly HashSet<int> _leadRemindedIds = new HashSet<int>();
        private readonly HashSet<int> _dueRemindedIds = new HashSet<int>();
        private readonly List<FaxRow> _visibleRows = new List<FaxRow>();
        private bool _showPresented;
        private int _page = 1;
        private DateTime _serverBaseTime = DateTime.Now;
        private DateTime _clientSyncTime = DateTime.UtcNow;
        private TimeSpan _lead = TimeSpan.FromMinutes(30);

        public PresentationsView(ServerServices services)
        {
            _services = services;
            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Background;

            var header = new UiSectionHeader
            {
                Title = "العروض الشخصية",
                Subtitle = "متابعة المواعيد بالعد التنازلي حسب توقيت الخادم والتنبيه قبل الموعد"
            };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, FaxTheme.Space2)
            };

            _tabs = new UiTabs();
            _tabs.SetTabs(new[] { ("pending", "قيد الانتظار"), ("all", "الكل (شامل ما تم عرضه)") }, "pending");
            _tabs.SelectedChanged += async (_, key) =>
            {
                _showPresented = key == "all";
                _page = 1;
                await LoadAsync();
            };

            var refreshBtn = new UiButton { Text = "تحديث", Variant = UiButtonVariant.Outline, Width = 96, Height = FaxTheme.CompactControlHeight };
            refreshBtn.Click += async (_, _) => await LoadAsync();

            var markBtn = new UiButton { Text = "تم العرض", Variant = UiButtonVariant.Primary, Width = 115, Height = FaxTheme.CompactControlHeight };
            markBtn.Click += async (_, _) => await MarkSelectedPresentedAsync();

            toolbar.Controls.Add(_tabs);
            toolbar.Controls.Add(refreshBtn);
            toolbar.Controls.Add(markBtn);

            var gridCard = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(FaxTheme.Space2) };
            _grid = new UiDataGrid();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "RegistryNo", HeaderText = "رقم القيد", FillWeight = 15 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Subject", HeaderText = "الموضوع", FillWeight = 28 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SourceName", HeaderText = "جهة الوارد", FillWeight = 14 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ScheduledAt", HeaderText = "موعد العرض", FillWeight = 16 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Countdown", HeaderText = "الوقت المتبقي", FillWeight = 17 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "الحالة", FillWeight = 10 });
            _grid.CellDoubleClick += async (_, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < _visibleRows.Count)
                {
                    using var dlg = new FaxDetailsForm(_services, _visibleRows[e.RowIndex].Id);
                    dlg.ShowDialog(FindForm());
                    if (dlg.Modified)
                        await LoadAsync();
                }
            };

            _pagination = new UiPagination();
            _pagination.PageChanged += async (_, p) => { _page = p; await LoadAsync(); };

            _emptyState = new UiEmptyState { Visible = false, Title = "لا توجد عروض شخصية" };

            gridCard.Controls.Add(_grid);
            gridCard.Controls.Add(_emptyState);
            gridCard.Controls.Add(_pagination);

            Controls.Add(gridCard);
            Controls.Add(toolbar);
            Controls.Add(header);

            _tickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _tickTimer.Tick += (_, _) => UpdateCountdowns();
            _tickTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _tickTimer.Dispose();
            base.Dispose(disposing);
        }

        public async Task LoadAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                using (var conn = await _services.Db.OpenAsync(ct))
                {
                    _serverBaseTime = await conn.ExecuteScalarAsync<DateTime>(
                        new CommandDefinition("SELECT NOW();", cancellationToken: ct));
                    _clientSyncTime = DateTime.UtcNow;
                }

                var leadMinutes = await _services.Settings.GetReminderMinutesAsync(ct);
                _lead = TimeSpan.FromMinutes(leadMinutes);

                var pageData = await _services.Faxes.SearchAsync(FaxScope.Active, null, presentationsOnly: true, _page, ct);
                var filtered = _showPresented
                    ? pageData.Items
                    : pageData.Items.Where(r => !r.PresentedAt.HasValue).ToList();

                _visibleRows.Clear();
                _visibleRows.AddRange(filtered);

                _grid.Rows.Clear();
                foreach (var row in _visibleRows)
                {
                    _grid.Rows.Add(
                        row.RegistryNo,
                        row.Subject,
                        row.SourceName,
                        row.ScheduledAt?.ToString("yyyy-MM-dd HH:mm") ?? "—",
                        string.Empty,
                        row.PresentedAt.HasValue ? "تم العرض" : "قيد الانتظار");
                }

                _pagination.UpdateState(_page, pageData.TotalCount, FaxRepository.PageSize);
                _grid.Visible = _visibleRows.Count > 0;
                _emptyState.Visible = _visibleRows.Count == 0;
                UpdateCountdowns();
            });
        }

        private void UpdateCountdowns()
        {
            if (!Visible || _visibleRows.Count == 0)
                return;

            var serverNow = _serverBaseTime + (DateTime.UtcNow - _clientSyncTime);

            for (var i = 0; i < _visibleRows.Count && i < _grid.Rows.Count; i++)
            {
                var row = _visibleRows[i];
                var gridRow = _grid.Rows[i];

                if (row.PresentedAt.HasValue)
                {
                    gridRow.Cells["Countdown"].Value = "تم العرض";
                    var ok = FaxTheme.Status(SemanticStatus.Delivered);
                    gridRow.Cells["Countdown"].Style.BackColor = ok.BackColor;
                    gridRow.Cells["Countdown"].Style.ForeColor = ok.ForeColor;
                    continue;
                }

                if (!row.ScheduledAt.HasValue)
                    continue;

                var state = Countdown.Get(row.ScheduledAt.Value, serverNow, _lead);
                gridRow.Cells["Countdown"].Value = state.Text;

                if (state.IsOverdue)
                {
                    var danger = FaxTheme.Status(SemanticStatus.Overdue);
                    gridRow.DefaultCellStyle.BackColor = danger.BackColor;
                    gridRow.DefaultCellStyle.ForeColor = danger.ForeColor;
                }
                else if (state.ShouldRemind)
                {
                    var warn = FaxTheme.Status(SemanticStatus.Pending);
                    gridRow.Cells["Countdown"].Style.BackColor = warn.BackColor;
                    gridRow.Cells["Countdown"].Style.ForeColor = warn.ForeColor;
                }
                else
                {
                    var acc = FaxTheme.Status(SemanticStatus.PresentationDue);
                    gridRow.Cells["Countdown"].Style.BackColor = acc.BackColor;
                    gridRow.Cells["Countdown"].Style.ForeColor = acc.ForeColor;
                }

                if (state.IsDue && _dueRemindedIds.Add(row.Id))
                {
                    UiToast.ShowToast(FindForm(), $"حان موعد العرض الشخصي: {row.RegistryNo}", SemanticStatus.Overdue);
                }
                else if (state.ShouldRemind && !state.IsDue && _leadRemindedIds.Add(row.Id))
                {
                    UiToast.ShowToast(FindForm(), $"تذكير بعرض قريب: {row.RegistryNo}", SemanticStatus.Pending);
                }
            }
        }

        private async Task MarkSelectedPresentedAsync()
        {
            if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0 || _grid.CurrentRow.Index >= _visibleRows.Count)
                return;

            var fax = _visibleRows[_grid.CurrentRow.Index];
            if (fax.PresentedAt.HasValue)
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Faxes.MarkPresentedAsync(fax.Id, ct);
                UiToast.ShowToast(FindForm(), "تم تسجيل إتمام العرض الشخصي.");
                await LoadAsync();
            });
        }
    }
}
