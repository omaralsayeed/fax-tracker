using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Services;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ClientApp.Forms
{
    internal sealed class ClientPresentationsView : UserControl
    {
        private readonly ClientServices _services;
        private readonly UiTabs _tabs;
        private readonly UiDataGrid _grid;
        private readonly UiPagination _pagination;
        private readonly UiEmptyState _emptyState;
        private readonly UiBanner _banner;
        private readonly UiButton _refreshBtn;
        private readonly UiCheckBox _showOthersCheck;
        private readonly System.Windows.Forms.Timer _tickTimer;
        private readonly HashSet<int> _leadRemindedIds = new HashSet<int>();
        private readonly HashSet<int> _dueRemindedIds = new HashSet<int>();
        private readonly List<FaxRow> _visibleRows = new List<FaxRow>();
        private readonly Dictionary<int, (string Text, SemanticStatus Status)> _countdownStates = new Dictionary<int, (string, SemanticStatus)>();
        private bool _showPresented;
        private bool _includeOthers;
        private bool _loading;
        private int _page = 1;
        private DateTime _serverBaseTime = DateTime.Now;
        private DateTime _clientSyncTime = DateTime.UtcNow;
        private TimeSpan _lead = TimeSpan.FromMinutes(30);

        public ClientPresentationsView(ClientServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));

            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Background;

            var header = new UiSectionHeader
            {
                Title = "العروض الشخصية",
                Subtitle = "متابعة مواعيد العروض بالعد التنازلي حسب توقيت الخادم (للعرض فقط)"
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
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 2, FaxTheme.Space3, 0)
            };
            _refreshBtn.FitWidth(116, 28);
            _refreshBtn.Click += async (_, _) => await LoadAsync();

            _showOthersCheck = new UiCheckBox
            {
                Text = "إظهار عروض الأفرع الأخرى",
                AutoSize = true,
                Margin = new Padding(0, 8, 0, 0),
                AccessibleName = "إظهار عروض الأفرع الأخرى"
            };
            _showOthersCheck.CheckedChanged += async (_, _) =>
            {
                _includeOthers = _showOthersCheck.Checked;
                _page = 1;
                await LoadAsync();
            };

            toolbar.Controls.Add(_tabs);
            toolbar.Controls.Add(_refreshBtn);
            toolbar.Controls.Add(_showOthersCheck);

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
                    using var dlg = new ClientFaxDetailsForm(_services, _visibleRows[e.RowIndex].Id);
                    dlg.ShowDialog(FindForm());
                    await LoadAsync();
                }
            };

            _pagination = new UiPagination();
            _pagination.PageChanged += async (_, p) => { _page = p; await LoadAsync(); };

            _emptyState = new UiEmptyState
            {
                Visible = false,
                Title = "لا توجد عروض شخصية",
                Subtitle = "ستظهر هنا العروض الشخصية المسجلة لفاكسات فرعك."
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

        public Task InitializeAsync() => LoadAsync();

        public Task RefreshAsync() => LoadAsync();

        private async Task LoadAsync()
        {
            if (_loading)
                return;

            _loading = true;
            _banner.Clear();
            _refreshBtn.IsLoading = true;
            try
            {
                var serverNow = await _services.Gateway.ServerNowAsync();
                var leadMinutes = await _services.Gateway.GetReminderMinutesAsync();
                var pageData = await _services.Gateway.ListFaxesAsync(null, _includeOthers, presentationsOnly: true, _page);
                _services.NotifySuccess();

                _serverBaseTime = serverNow;
                _clientSyncTime = DateTime.UtcNow;
                _lead = TimeSpan.FromMinutes(leadMinutes);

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
                    var idx = _grid.Rows.Add(
                        row.RegistryNo,
                        row.Subject,
                        row.SourceName,
                        row.ScheduledAt?.ToString("yyyy-MM-dd HH:mm") ?? "—",
                        string.Empty,
                        string.Empty);
                    _grid.Rows[idx].Height = 46;
                }

                _pagination.UpdateState(_page, pageData.TotalCount, 50);
                _grid.Visible = _visibleRows.Count > 0;
                _emptyState.Visible = _visibleRows.Count == 0;
                UpdateCountdowns();
            }
            catch (Exception ex)
            {
                ClientServices.HandleError(_services, _banner, ex);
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
    }
}
