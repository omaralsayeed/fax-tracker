using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ClientApp.Forms
{
    internal sealed class ClientFaxListView : UserControl
    {
        private readonly ClientServices _services;
        private readonly FaxListPresenter _presenter;
        private readonly FilterPanel _filterPanel;
        private readonly FaxGrid _grid;
        private readonly UiBanner _banner;
        private readonly UiButton _refreshBtn;
        private readonly UiCheckBox _showOthersCheck;

        private bool _includeOthers;
        private bool _referencesLoaded;
        private bool _initialized;
        private bool _loading;

        public ClientFaxListView(ClientServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));

            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Background;

            _presenter = new FaxListPresenter((scope, filter, page, ct) =>
                _services.Gateway.ListFaxesAsync(filter, _includeOthers, presentationsOnly: false, page, ct));

            var header = new UiSectionHeader
            {
                Title = "الفاكسات الواردة",
                Subtitle = "فاكسات فرعك، مع إمكانية عرض فاكسات الأفرع الأخرى للاطلاع فقط"
            };

            _banner = new UiBanner { Dock = DockStyle.Top };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, FaxTheme.Space3)
            };

            _refreshBtn = new UiButton
            {
                Text = "تحديث",
                LoadingText = "جارٍ التحديث...",
                Variant = UiButtonVariant.Outline,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, FaxTheme.Space3, 0)
            };
            _refreshBtn.FitWidth(116, 28);
            _refreshBtn.Click += async (_, _) => await RefreshAsync();

            _showOthersCheck = new UiCheckBox
            {
                Text = "إظهار فاكسات الأفرع الأخرى",
                AutoSize = true,
                Margin = new Padding(0, 8, 0, 0),
                AccessibleName = "إظهار فاكسات الأفرع الأخرى"
            };
            _showOthersCheck.CheckedChanged += async (_, _) =>
            {
                _includeOthers = _showOthersCheck.Checked;
                if (_initialized)
                    await ReloadWithCurrentFilterAsync();
            };

            toolbar.Controls.Add(_refreshBtn);
            toolbar.Controls.Add(_showOthersCheck);

            _filterPanel = new FilterPanel();
            _filterPanel.Changed += async (_, filter) => await ApplyFilterAsync(filter);

            _grid = new FaxGrid { ShowSelection = false };
            _grid.ConfigureActions(
                (FaxRowActionKind.View, "عرض", true),
                (FaxRowActionKind.View, string.Empty, false),
                (FaxRowActionKind.View, string.Empty, false));
            _grid.PageChanged += async (_, page) => await GoToPageAsync(page);
            _grid.RowDoubleClicked += async (_, row) => await OpenDetailsAsync(row.Id);
            _grid.RowActionClicked += async (_, args) => await HandleRowActionAsync(args.Row, args.Action);

            var filterSpacer = new Panel
            {
                Dock = DockStyle.Top,
                Height = 14,
                BackColor = Color.Transparent
            };

            var gridCard = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(FaxTheme.Space2) };
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(filterSpacer);
            Controls.Add(_filterPanel);
            Controls.Add(toolbar);
            Controls.Add(_banner);
            Controls.Add(header);
        }

        public void SetCompactMode(bool compact) => _grid.SetCompactColumns(compact);

        public Task InitializeAsync() => LoadAsync();

        public Task RefreshAsync() => LoadAsync();

        /// <summary>Opens the details of a specific fax (used by tray notifications).</summary>
        public Task OpenFaxAsync(int faxId) => OpenDetailsAsync(faxId);

        private async Task LoadAsync()
        {
            if (_loading)
                return;

            _loading = true;
            _banner.Clear();
            _refreshBtn.IsLoading = true;
            if (!_initialized)
                _grid.SetLoading(true);

            try
            {
                var refs = await _services.GetReferenceDataAsync();
                if (!_referencesLoaded)
                {
                    _filterPanel.SetReferenceData(refs.Branches, refs.Sources);
                    _referencesLoaded = true;
                }

                if (!_initialized)
                {
                    _initialized = true;
                    await _presenter.SetScopeAsync(FaxScope.Active);
                }
                else
                {
                    await _presenter.LoadAsync();
                }

                BindGrid();
                _services.NotifySuccess();
            }
            catch (Exception ex)
            {
                ClientServices.HandleError(_services, _banner, ex);
            }
            finally
            {
                _loading = false;
                _refreshBtn.IsLoading = false;
                _grid.SetLoading(false);
            }
        }

        private async Task ReloadWithCurrentFilterAsync()
        {
            if (_loading)
                return;

            _loading = true;
            _banner.Clear();
            _refreshBtn.IsLoading = true;
            try
            {
                await _presenter.SetFilterAsync(_filterPanel.BuildFilter());
                _initialized = true;
                BindGrid();
                _services.NotifySuccess();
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

        private Task ApplyFilterAsync(FaxFilter filter) => ReloadWithCurrentFilterAsync(filter);

        private async Task ReloadWithCurrentFilterAsync(FaxFilter filter)
        {
            if (_loading)
                return;

            _loading = true;
            _banner.Clear();
            _refreshBtn.IsLoading = true;
            try
            {
                await _presenter.SetFilterAsync(filter);
                _initialized = true;
                BindGrid();
                _services.NotifySuccess();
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

        private async Task GoToPageAsync(int page)
        {
            if (_loading)
                return;

            _loading = true;
            _banner.Clear();
            try
            {
                await _presenter.GoToPageAsync(page);
                _initialized = true;
                BindGrid();
                _services.NotifySuccess();
            }
            catch (Exception ex)
            {
                ClientServices.HandleError(_services, _banner, ex);
            }
            finally
            {
                _loading = false;
            }
        }

        private void BindGrid()
        {
            _grid.Bind(_presenter.Items, _presenter.CurrentPage, _presenter.TotalCount, _presenter.SelectedIds);
        }

        private async Task OpenDetailsAsync(int faxId)
        {
            using var form = new ClientFaxDetailsForm(_services, faxId);
            form.ShowDialog(FindForm());
            await RefreshAsync();
        }

        private async Task HandleRowActionAsync(FaxRow row, FaxRowActionKind action)
        {
            switch (action)
            {
                case FaxRowActionKind.View:
                    await OpenDetailsAsync(row.Id);
                    break;

            }
        }
    }
}

