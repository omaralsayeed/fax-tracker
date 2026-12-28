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
        private readonly UiBanner _banner;
        private readonly UiButton _refreshBtn;
        private readonly UiButton _markBtn;
        private readonly System.Windows.Forms.Timer _tickTimer;
        private readonly HashSet<int> _leadRemindedIds = new HashSet<int>();
        private readonly HashSet<int> _dueRemindedIds = new HashSet<int>();
        private readonly List<FaxRow> _visibleRows = new List<FaxRow>();
        private readonly Dictionary<int, (string Text, SemanticStatus Status)> _countdownStates = new Dictionary<int, (string, SemanticStatus)>();
        private bool _showPresented;
        private bool _loading;
        private int _page = 1;
        private DateTime _serverBaseTime = DateTime.Now;
        private DateTime _clientSyncTime = DateTime.UtcNow;
        private TimeSpan _lead = TimeSpan.FromMinutes(30);

        public PresentationsView(ServerServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Background;

            var header = new UiSectionHeader
            {
                Title = "العروض الشخصية",
                Subtitle = "متابعة المواعيد بالعد التنازلي حسب توقيت الخادم والتنبيه قبل الموعد"
            };

            _banner = new UiBanner { Dock = DockStyle.Top };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, FaxTheme.Space3)
            };

            _tabs = new UiTabs();
            _tabs.SetTabs(new[] { ("pending", "قيد الانتظار"), ("all", "الكل (شامل ما تم عرضه)") }, "pending");
            _tabs.SelectedChanged += async (_, key) =>
            {
                _showPresented = key == "all";
                _page = 1;
                await LoadAsync();
            };

            _refreshBtn = new UiButton
            {
                Text = "تحديث",
                LoadingText = "جارٍ التحديث...",
                Variant = UiButtonVariant.Outline,
                Width = 112,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 2, FaxTheme.Space3, 0)
            };
            _refreshBtn.Click += async (_, _) => await LoadAsync();

            _markBtn = new UiButton
            {
                Text = "تسجيل تم العرض",
                Variant = UiButtonVariant.Primary,
                Width = 132,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 2, 0, 0)
            };
            _markBtn.Click += async (_, _) => await MarkSelectedPresentedAsync();

            toolbar.Controls.Add(_tabs);
            toolbar.Controls.Add(_refreshBtn);
            toolbar.Controls.Add(_markBtn);

            var gridCard = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(FaxTheme.Space2) };
            _grid = new UiDataGrid();
            _grid.Columns.Add(CreateFillColumn("RegistryNo", "رقم القيد", 14, 104));
            _grid.Columns.Add(CreateFillColumn("Subject", "الموضوع", 30, 160));
            _grid.Columns.Add(CreateFillColumn("SourceName", "جهة الوارد", 14, 110));
            _grid.Columns.Add(CreateFillColumn("ScheduledAt", "موعد العرض", 16, 136));
            _grid.Columns.Add(CreateFillColumn("Countdown", "الوقت المتبقي", 14, 112));
            _grid.Columns.Add(CreateFillColumn("Status", "الحالة", 12, 96));
            _grid.CellPainting += Grid_CellPainting;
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

            _emptyState = new UiEmptyState
            {
                Visible = false,
                Title = "لا توجد عروض شخصية",
                Subtitle = "ستظهر هنا العروض الشخصية المسجلة للفاكسات."
            };

            gridCard.Controls.Add(_grid);
            gridCard.Controls.Add(_emptyState);
            gridCard.Controls.Add(_pagination);

            Controls.Add(gridCard);
            Controls.Add(toolbar);
            Controls.Add(_banner);
            Controls.Add(header);

            _tickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _tickTimer.Tick += (_, _) => UpdateCountdowns();
            _tickTimer.Start();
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
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= _visibleRows.Count)
                return;

            var columnName = _grid.Columns[e.ColumnIndex].Name;
            if (columnName != "Status" && columnName != "Countdown")
                return;

            var selected = _grid.Rows[e.RowIndex].Selected;
            var alternate = e.RowIndex % 2 == 1;
            UiGridPaint.PaintRowBackground(_grid, e.Graphics, e.CellBounds, selected, alternate);

            var row = _visibleRows[e.RowIndex];
            if (columnName == "Status")
            {
                var presented = row.PresentedAt.HasValue;
                UiGridPaint.PaintPill(
                    e.Graphics,
                    e.CellBounds,
                    presented ? "تم العرض" : "قيد الانتظار",
                    presented ? SemanticStatus.Delivered : SemanticStatus.Pending);
            }
            else
            {
                var state = _countdownStates.TryGetValue(row.Id, out var cached)
                    ? cached
                    : (Text: "—", Status: SemanticStatus.Neutral);
                UiGridPaint.PaintPill(e.Graphics, e.CellBounds, state.Text, state.Status);
            }

            using var pen = new Pen(FaxTheme.Border, 1f);
            e.Graphics.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right - 1, e.CellBounds.Bottom - 1);
            e.Handled = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _tickTimer.Dispose();
            base.Dispose(disposing);
        }

        public async Task LoadAsync()
        {
            if (_loading)
                return;

            _loading = true;
            _banner.Clear();
            _refreshBtn.IsLoading = true;
            try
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
                    _countdownStates.Clear();

                    _grid.Rows.Clear();
                    foreach (var row in _visibleRows)
                    {
                        _countdownStates[row.Id] = (row.ScheduledAt.HasValue ? "..." : "—", SemanticStatus.Neutral);
                        _grid.Rows.Add(
                            row.RegistryNo,
                            row.Subject,
                            row.SourceName,
                            row.ScheduledAt?.ToString("yyyy-MM-dd HH:mm") ?? "—",
                            string.Empty,
                            string.Empty);
                    }

                    _pagination.UpdateState(_page, pageData.TotalCount, FaxRepository.PageSize);
                    _grid.Visible = _visibleRows.Count > 0;
                    _emptyState.Visible = _visibleRows.Count == 0;
                    UpdateCountdowns();
                });
            }
            finally
            {
                _loading = false;
                _refreshBtn.IsLoading = false;
            }
        }

        private void UpdateCountdowns()
        {
            if (!Visible || _visibleRows.Count == 0)
                return;

            var serverNow = _serverBaseTime + (DateTime.UtcNow - _clientSyncTime);
            var changed = false;

            for (var i = 0; i < _visibleRows.Count && i < _grid.Rows.Count; i++)
            {
                var row = _visibleRows[i];

                if (row.PresentedAt.HasValue)
                {
                    var done = (Text: "تم العرض", Status: SemanticStatus.Delivered);
                    if (!_countdownStates.TryGetValue(row.Id, out var oldDone) || oldDone != done)
                    {
                        _countdownStates[row.Id] = done;
                        changed = true;
                    }
                    continue;
                }

                if (!row.ScheduledAt.HasValue)
                    continue;

                var state = Countdown.Get(row.ScheduledAt.Value, serverNow, _lead);
                var status = state.IsOverdue
                    ? SemanticStatus.Overdue
                    : state.ShouldRemind ? SemanticStatus.Pending : SemanticStatus.PresentationDue;
                var value = (Text: state.Text, Status: status);
                if (!_countdownStates.TryGetValue(row.Id, out var old) || old != value)
                {
                    _countdownStates[row.Id] = value;
                    changed = true;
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

            if (changed)
                _grid.Invalidate();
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
