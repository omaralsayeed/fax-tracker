using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class FaxListView : UserControl
    {
        private readonly ServerServices _services;
        private readonly FaxScope _scope;
        private readonly FaxListPresenter _presenter;
        private readonly FilterPanel _filterPanel;
        private readonly FaxGrid _grid;
        private readonly UiBanner _banner;
        private readonly Label _selectionLabel;
        private readonly UiButton _addBtn;
        private readonly UiButton _refreshBtn;
        private readonly UiButton _bulkArchiveBtn;
        private readonly UiButton _bulkDeleteBtn;
        private readonly UiButton _bulkDeliverBtn;
        private readonly UiButton _bulkPrintBtn;
        private readonly UiButton _bulkRestoreBtn;
        private readonly UiButton _bulkPurgeBtn;
        private IReadOnlyList<Branch> _branches = Array.Empty<Branch>();
        private int _filterRequestId;

        public FaxListView(ServerServices services, FaxScope scope)
        {
            _services = services;
            _scope = scope;

            RightToLeft = RightToLeft.Yes;
            Dock = DockStyle.Fill;
            BackColor = FaxTheme.Background;

            _presenter = new FaxListPresenter((s, f, p, ct) => _services.Faxes.SearchAsync(s, f, presentationsOnly: false, p, ct));

            var (headerTitle, headerSubtitle) = _scope switch
            {
                FaxScope.Archived => ("الأرشيف", "الفاكسات المؤرشفة — يمكن استعادتها أو تسليمها أو حذفها"),
                FaxScope.Trash => ("سلة المحذوفات", "الفاكسات المحذوفة مؤقتاً — يمكن استعادتها أو حذفها نهائياً"),
                _ => ("الفاكسات الواردة", "عرض وبحث وإدارة الفاكسات حسب الأفرع وجهات الوارد")
            };

            var header = new UiSectionHeader
            {
                Title = headerTitle,
                Subtitle = headerSubtitle
            };

            _banner = new UiBanner { Dock = DockStyle.Top };

            var toolbarRow = new Panel
            {
                Dock = DockStyle.Top,
                Height = FaxTheme.ControlHeight + FaxTheme.Space3,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, FaxTheme.Space3)
            };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0)
            };

            UiButton MakeToolbarButton(string text, UiButtonVariant variant, int minWidth, bool visible)
            {
                var btn = new UiButton
                {
                    Text = text,
                    Variant = variant,
                    Height = FaxTheme.ControlHeight,
                    Visible = visible,
                    Margin = new Padding(0, 0, FaxTheme.Space2, FaxTheme.Space1)
                };
                btn.FitWidth(minWidth, 30);
                return btn;
            }

            _addBtn = MakeToolbarButton("تسجيل فاكس", UiButtonVariant.Primary, 146, _scope == FaxScope.Active);
            _addBtn.Click += async (_, _) => await AddFaxAsync();

            _refreshBtn = MakeToolbarButton("تحديث", UiButtonVariant.Outline, 108, true);
            _refreshBtn.Click += async (_, _) => await ReloadAsync();

            _bulkArchiveBtn = MakeToolbarButton("أرشفة المحدد", UiButtonVariant.Secondary, 148, _scope == FaxScope.Active);
            _bulkArchiveBtn.Click += async (_, _) => await BulkArchiveAsync(true);

            _bulkDeliverBtn = MakeToolbarButton("تسليم المحدد", UiButtonVariant.Outline, 148, _scope == FaxScope.Active);
            _bulkDeliverBtn.Click += async (_, _) => await BulkDeliverAsync();

            _bulkDeleteBtn = MakeToolbarButton("حذف المحدد", UiButtonVariant.Danger, 138, _scope != FaxScope.Trash);
            _bulkDeleteBtn.Click += async (_, _) => await BulkTrashAsync();

            _bulkPrintBtn = MakeToolbarButton("طباعة المحدد", UiButtonVariant.Outline, 148, _scope != FaxScope.Trash);
            _bulkPrintBtn.Click += async (_, _) => await BulkPrintAsync();

            _bulkRestoreBtn = MakeToolbarButton("استعادة المحدد", UiButtonVariant.Outline, 154, _scope != FaxScope.Active);
            _bulkRestoreBtn.Click += async (_, _) => await BulkRestoreAsync();

            _bulkPurgeBtn = MakeToolbarButton("حذف نهائي", UiButtonVariant.Danger, 132, _scope == FaxScope.Trash);
            _bulkPurgeBtn.Click += async (_, _) => await BulkPurgeAsync();

            _selectionLabel = new Label
            {
                Dock = DockStyle.Left,
                AutoSize = false,
                Width = 104,
                Font = FaxTheme.BodyBold,
                ForeColor = FaxTheme.Primary,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(4, 0, 4, 0),
                Text = "المحدد: 0",
                UseMnemonic = false
            };
            toolbar.Controls.Add(_addBtn);
            toolbar.Controls.Add(_refreshBtn);
            toolbar.Controls.Add(_bulkArchiveBtn);
            toolbar.Controls.Add(_bulkDeliverBtn);
            toolbar.Controls.Add(_bulkDeleteBtn);
            toolbar.Controls.Add(_bulkPrintBtn);
            toolbar.Controls.Add(_bulkRestoreBtn);
            toolbar.Controls.Add(_bulkPurgeBtn);

            toolbar.SizeChanged += (_, _) =>
            {
                var targetH = Math.Max(FaxTheme.ControlHeight, toolbar.GetPreferredSize(new Size(Math.Max(100, toolbar.ClientSize.Width), 0)).Height) + FaxTheme.Space3;
                if (toolbarRow.Height != targetH)
                    toolbarRow.Height = targetH;
            };

            toolbarRow.Controls.Add(toolbar);
            toolbarRow.Controls.Add(_selectionLabel);

            _filterPanel = new FilterPanel();
            _filterPanel.Changed += async (_, filter) => await ApplyFilterAsync(filter);

            _grid = new FaxGrid();
            ConfigureGridActions();
            _grid.SelectionToggled += (_, sel) =>
            {
                _presenter.SetSelected(sel.FaxId, sel.Selected);
                UpdateSelectionUi();
            };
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
            Controls.Add(toolbarRow);
            Controls.Add(_banner);
            Controls.Add(header);

            UpdateSelectionUi();
        }

        public void SetCompactMode(bool compact) => _grid.SetCompactColumns(compact);

        public async Task InitializeAsync()
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                _branches = await _services.Branches.ListAsync(includeInactive: true, ct);
                var sources = await _services.Sources.ListAsync(ct);
                _filterPanel.SetReferenceData(_branches, sources);
                await _presenter.SetScopeAsync(_scope, ct);
                BindGrid();
            });
        }

        public async Task ReloadAsync()
        {
            _banner.Clear();
            await AsyncRunner.RunAsync(this, async ct =>
            {
                _grid.SetLoading(true);
                await _presenter.LoadAsync(ct);
                BindGrid();
            });
        }

        private void ConfigureGridActions()
        {
            if (_scope == FaxScope.Active)
            {
                _grid.ConfigureActions(
                    (FaxRowActionKind.View, "عرض", true),
                    (FaxRowActionKind.Archive, "أرشفة", true),
                    (FaxRowActionKind.Deliver, "تسليم", true));
            }
            else if (_scope == FaxScope.Archived)
            {
                _grid.ConfigureActions(
                    (FaxRowActionKind.View, "عرض", true),
                    (FaxRowActionKind.Restore, "استعادة", true),
                    (FaxRowActionKind.Deliver, "تسليم", true));
            }
            else
            {
                _grid.ConfigureActions(
                    (FaxRowActionKind.View, "عرض", true),
                    (FaxRowActionKind.Restore, "استعادة", true),
                    (FaxRowActionKind.Purge, "حذف نهائي", true));
            }
        }

        private async Task ApplyFilterAsync(FaxFilter filter)
        {
            // Do NOT call AsyncRunner.RunAsync(this, ...) here: disabling the UserControl
            // steals keyboard focus from the search textbox while the user is typing.
            var requestId = ++_filterRequestId;
            _banner.Clear();
            _refreshBtn.IsLoading = true;
            try
            {
                await _presenter.SetFilterAsync(filter);
                if (requestId == _filterRequestId && !IsDisposed)
                    BindGrid();
            }
            catch (Exception ex)
            {
                if (requestId == _filterRequestId && !IsDisposed)
                {
                    AsyncRunner.LogException(ex);
                    _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
                }
            }
            finally
            {
                if (requestId == _filterRequestId && !IsDisposed)
                    _refreshBtn.IsLoading = false;
            }
        }

        private async Task GoToPageAsync(int page)
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _presenter.GoToPageAsync(page, ct);
                BindGrid();
            });
        }

        private void BindGrid()
        {
            _grid.Bind(_presenter.Items, _presenter.CurrentPage, _presenter.TotalCount, _presenter.SelectedIds);
            UpdateSelectionUi();
        }

        private void UpdateSelectionUi()
        {
            var hasSel = _presenter.HasSelection;
            _selectionLabel.Text = $"المحدد: {_presenter.SelectedIds.Count}";
            _bulkArchiveBtn.Enabled = hasSel;
            _bulkDeliverBtn.Enabled = hasSel;
            _bulkDeleteBtn.Enabled = hasSel;
            _bulkPrintBtn.Enabled = hasSel;
            _bulkRestoreBtn.Enabled = hasSel;
            _bulkPurgeBtn.Enabled = hasSel;
        }

        private async Task AddFaxAsync()
        {
            using var form = new FaxEditForm(_services);
            if (form.ShowDialog(FindForm()) == DialogResult.OK)
                await ReloadAsync();
        }

        private async Task OpenDetailsAsync(int faxId)
        {
            using var form = new FaxDetailsForm(_services, faxId);
            form.ShowDialog(FindForm());
            if (form.Modified)
                await ReloadAsync();
        }

        private async Task HandleRowActionAsync(FaxRow row, FaxRowActionKind action)
        {
            switch (action)
            {
                case FaxRowActionKind.View:
                    await OpenDetailsAsync(row.Id);
                    break;
                case FaxRowActionKind.Archive:
                    await AsyncRunner.RunAsync(this, async ct =>
                    {
                        await _services.Faxes.SetArchivedAsync(new[] { row.Id }, true, ct);
                        await _presenter.LoadAsync(ct);
                        BindGrid();
                    });
                    break;
                case FaxRowActionKind.Deliver:
                    using (var dlg = new DeliveryForm(_services, row.Id, _branches.Where(b => b.IsActive).ToList()))
                    {
                        if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
                            await ReloadAsync();
                    }
                    break;
                case FaxRowActionKind.Restore:
                    await AsyncRunner.RunAsync(this, async ct =>
                    {
                        if (_scope == FaxScope.Archived)
                            await _services.Faxes.SetArchivedAsync(new[] { row.Id }, false, ct);
                        else
                            await _services.Faxes.RestoreAsync(new[] { row.Id }, ct);
                        await _presenter.LoadAsync(ct);
                        BindGrid();
                    });
                    break;
                case FaxRowActionKind.Purge:
                    if (UiConfirmDialog.Show(FindForm(), "تأكيد الحذف النهائي", $"هل أنت متأكد من حذف الفاكس {row.RegistryNo} نهائياً؟ لا يمكن التراجع.", danger: true))
                    {
                        await AsyncRunner.RunAsync(this, async ct =>
                        {
                            await _services.Faxes.PurgeAsync(new[] { row.Id }, ct);
                            await _presenter.LoadAsync(ct);
                            BindGrid();
                        });
                    }
                    break;
            }
        }

        private async Task BulkArchiveAsync(bool archive)
        {
            var ids = _presenter.GetSelectedIdsList();
            if (ids.Count == 0) return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Faxes.SetArchivedAsync(ids, archive, ct);
                _presenter.SelectAllOnPage(false);
                await _presenter.LoadAsync(ct);
                BindGrid();
            });
        }

        private async Task BulkRestoreAsync()
        {
            var ids = _presenter.GetSelectedIdsList();
            if (ids.Count == 0) return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                if (_scope == FaxScope.Archived)
                    await _services.Faxes.SetArchivedAsync(ids, false, ct);
                else
                    await _services.Faxes.RestoreAsync(ids, ct);
                _presenter.SelectAllOnPage(false);
                await _presenter.LoadAsync(ct);
                BindGrid();
            });
        }

        private async Task BulkTrashAsync()
        {
            var ids = _presenter.GetSelectedIdsList();
            if (ids.Count == 0) return;

            if (!UiConfirmDialog.Show(FindForm(), "تأكيد الحذف", $"نقل {ids.Count} فاكس إلى سلة المحذوفات؟", danger: true))
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Faxes.TrashAsync(ids, ct);
                _presenter.SelectAllOnPage(false);
                await _presenter.LoadAsync(ct);
                BindGrid();
            });
        }

        private async Task BulkPurgeAsync()
        {
            var ids = _presenter.GetSelectedIdsList();
            if (ids.Count == 0) return;

            if (!UiConfirmDialog.Show(FindForm(), "تأكيد الحذف النهائي", $"حذف {ids.Count} فاكس نهائياً من النظام؟ لا يمكن التراجع.", danger: true))
                return;

            await AsyncRunner.RunAsync(this, async ct =>
            {
                await _services.Faxes.PurgeAsync(ids, ct);
                _presenter.SelectAllOnPage(false);
                await _presenter.LoadAsync(ct);
                BindGrid();
            });
        }

        private async Task BulkDeliverAsync()
        {
            var ids = _presenter.GetSelectedIdsList();
            if (ids.Count == 0) return;

            using var dlg = new DeliveryForm(_services, ids, _branches.Where(b => b.IsActive).ToList());
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK && dlg.BulkResult != null)
            {
                var res = dlg.BulkResult;
                if (res.Skipped.Count > 0)
                {
                    var skippedText = string.Join(Environment.NewLine, res.Skipped.Select(s => $"{s.RegistryNo}: {s.Reason}"));
                    UiDialog.ShowWarning(FindForm(), $"تم تسليم {res.Delivered} وتخطي {res.Skipped.Count}", skippedText);
                }
                else
                {
                    UiToast.ShowToast(FindForm(), $"تم تسليم {res.Delivered} فاكس بنجاح.");
                }

                await ReloadAsync();
            }
        }

        private async Task BulkPrintAsync()
        {
            var ids = _presenter.GetSelectedIdsList();
            if (ids.Count == 0) return;

            using var printDlg = new PrintDialog { UseEXDialog = true };
            if (printDlg.ShowDialog(FindForm()) != DialogResult.OK)
                return;

            var ok = await PrintProgressDialog.RunAsync(FindForm(), $"طباعة {ids.Count} فاكس...", async (progress, ct) =>
            {
                var detailsList = new List<FaxDetails>(ids.Count);
                foreach (var id in ids)
                {
                    var d = await _services.Faxes.GetAsync(id, ct);
                    if (d != null)
                        detailsList.Add(d);
                }

                await _services.Print.PrintAsync(detailsList, TemplateType.Fax, printDlg.PrinterSettings.PrinterName, progress, ct);

                foreach (var d in detailsList)
                    await _services.Api.LogFaxActionAsync(d.Id, AuditAction.Print, new { bulk = true }, ct);
            });

            if (ok)
                UiToast.ShowToast(FindForm(), "تمت طباعة الفاكسات المحددة.");
        }
    }
}


