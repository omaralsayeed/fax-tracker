using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui
{
    public sealed class FilterPanel : UiCard
    {
        // Row 1: Search field (with label) + primary actions on far left
        private readonly UiInput _searchInput;
        private readonly UiField _searchField;
        private readonly UiButton _applyButton;
        private readonly UiButton _toggleAdvancedButton;
        private readonly UiButton _resetButton;

        // Row 2: One-click quick filter chips
        private readonly FlowLayoutPanel _quickChipsPanel;
        private readonly QuickChipButton _chipAll;
        private readonly QuickChipButton _chipToday;
        private readonly QuickChipButton _chipLast7;
        private readonly QuickChipButton _chipUndelivered;
        private readonly QuickChipButton _chipDelivered;
        private readonly QuickChipButton _chipUnseen;
        private readonly QuickChipButton _chipPresentation;

        // Row 3: Active filter pills strip (only visible when filters > 0)
        private readonly FlowLayoutPanel _activePillsPanel;
        private readonly Label _activePillsTitle;

        // Collapsible advanced drawer
        private readonly Panel _advancedDrawer;
        private readonly UiField _deliveredField;
        private readonly UiButton _deliveredButton;
        private int _deliveredIndex;

        private readonly UiField _seenField;
        private readonly UiButton _seenButton;
        private int _seenIndex;

        private readonly UiField _presentationField;
        private readonly UiButton _presentationButton;
        private int _presentationIndex;

        private static readonly (string Label, string Glyph)[] DeliveredOptions =
        {
            ("الكل", UiIcons.LayerGroup),
            ("تم التسليم", UiIcons.CircleCheck),
            ("لم يُسلَّم", UiIcons.Clock)
        };

        private static readonly (string Label, string Glyph)[] SeenOptions =
        {
            ("الكل", UiIcons.LayerGroup),
            ("تمت المشاهدة", UiIcons.Eye),
            ("لم تُشاهد", UiIcons.Clock)
        };

        private static readonly (string Label, string Glyph)[] PresentationOptions =
        {
            ("الكل", UiIcons.LayerGroup),
            ("له عرض شخصي", UiIcons.Users),
            ("بدون عرض", UiIcons.Xmark)
        };

        private readonly UiField _fromField;
        private readonly UiDatePicker _fromDate;
        private readonly UiField _toField;
        private readonly UiDatePicker _toDate;
        private readonly UiButton _presetTodayBtn;
        private readonly UiButton _preset7DaysBtn;
        private readonly UiButton _presetMonthBtn;
        private readonly UiField _branchesField;
        private readonly UiButton _branchesButton;
        private readonly UiField _sourcesField;
        private readonly UiButton _sourcesButton;
        private ToolStripDropDown? _activePopup;

        private readonly List<Branch> _branches = new List<Branch>();
        private readonly List<Source> _sources = new List<Source>();
        private readonly HashSet<int> _selectedBranches = new HashSet<int>();
        private readonly HashSet<int> _selectedSources = new HashSet<int>();

        private readonly System.Windows.Forms.Timer _searchDebounceTimer;
        private bool _advancedExpanded;
        private bool _suppressEvents;
        private bool _layingOut;

        private const int FieldHeight = 62;
        private const int RowGap = 10;
        private const int ColumnGap = 10;

        public FilterPanel()
        {
            Dock = DockStyle.Top;
            AutoSize = false;
            Padding = new Padding(14, 12, 14, 12);
            Margin = new Padding(0, 0, 0, FaxTheme.Space3);

            // Debounced instant search
            _searchDebounceTimer = new System.Windows.Forms.Timer { Interval = 320 };
            _searchDebounceTimer.Tick += (_, _) =>
            {
                _searchDebounceTimer.Stop();
                if (!_suppressEvents)
                    NotifyChanged();
            };

            // ---- Collapsible advanced drawer ----
            _advancedDrawer = new Panel
            {
                RightToLeft = RightToLeft.Yes,
                BackColor = FaxTheme.SurfaceMuted,
                Visible = false,
                Padding = new Padding(12, 10, 12, 12)
            };
            _advancedDrawer.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(0, 0, Math.Max(1, _advancedDrawer.Width - 1), Math.Max(1, _advancedDrawer.Height - 1));
                using var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusControl);
                using (var bg = new SolidBrush(FaxTheme.SurfaceMuted))
                    g.FillPath(bg, path);
                using var pen = new Pen(FaxTheme.Border, 1f);
                g.DrawPath(pen, path);
            };

            _deliveredButton = CreateMultiSelectButton(DeliveredOptions[0].Label, "حالة التسليم");
            _deliveredButton.IconGlyph = UiIcons.PaperPlane;
            _deliveredField = new UiField("حالة التسليم", _deliveredButton);
            _deliveredButton.Click += (_, _) => ShowSingleSelectPopup(
                "حالة التسليم",
                DeliveredOptions,
                _deliveredIndex,
                _deliveredButton,
                idx =>
                {
                    _deliveredIndex = idx;
                    UpdateStatusButtons();
                    OnFilterControlChanged();
                });

            _seenButton = CreateMultiSelectButton(SeenOptions[0].Label, "حالة المشاهدة");
            _seenButton.IconGlyph = UiIcons.Eye;
            _seenField = new UiField("حالة المشاهدة", _seenButton);
            _seenButton.Click += (_, _) => ShowSingleSelectPopup(
                "حالة المشاهدة",
                SeenOptions,
                _seenIndex,
                _seenButton,
                idx =>
                {
                    _seenIndex = idx;
                    UpdateStatusButtons();
                    OnFilterControlChanged();
                });

            _presentationButton = CreateMultiSelectButton(PresentationOptions[0].Label, "العرض الشخصي");
            _presentationButton.IconGlyph = UiIcons.Users;
            _presentationField = new UiField("العرض الشخصي", _presentationButton);
            _presentationButton.Click += (_, _) => ShowSingleSelectPopup(
                "العرض الشخصي",
                PresentationOptions,
                _presentationIndex,
                _presentationButton,
                idx =>
                {
                    _presentationIndex = idx;
                    UpdateStatusButtons();
                    OnFilterControlChanged();
                });

            _fromDate = new UiDatePicker
            {
                ShowCheckBox = true,
                Checked = false,
                Value = DateTime.Today.AddDays(-30),
                AccessibleName = "تم تسليمه من تاريخ"
            };
            _fromDate.ValueChanged += (_, _) => OnFilterControlChanged();
            _fromField = new UiField("تم تسليمه من تاريخ", _fromDate);

            _toDate = new UiDatePicker
            {
                ShowCheckBox = true,
                Checked = false,
                Value = DateTime.Today,
                AccessibleName = "إلى تاريخ"
            };
            _toDate.ValueChanged += (_, _) => OnFilterControlChanged();
            _toField = new UiField("إلى تاريخ", _toDate);

            _presetTodayBtn = CreatePresetButton("اليوم", () => SetDateRange(DateTime.Today, DateTime.Today));
            _preset7DaysBtn = CreatePresetButton("7 أيام", () => SetDateRange(DateTime.Today.AddDays(-6), DateTime.Today));
            _presetMonthBtn = CreatePresetButton("هذا الشهر", () =>
            {
                var start = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                SetDateRange(start, DateTime.Today);
            });

            _branchesButton = CreateMultiSelectButton("كل الأفرع", "اختر الأفرع");
            _branchesButton.IconGlyph = UiIcons.Users;
            _branchesField = new UiField("الأفرع", _branchesButton);
            _branchesButton.Click += (_, _) => ShowMultiSelectPopup(
                "اختر الأفرع",
                _branches.Select(b => (b.Id, b.Name)).ToList(),
                _selectedBranches,
                _branchesButton,
                UpdateBranchButtonText);

            _sourcesButton = CreateMultiSelectButton("كل الجهات", "اختر جهات الوارد");
            _sourcesButton.IconGlyph = UiIcons.Building;
            _sourcesField = new UiField("جهات الوارد", _sourcesButton);
            _sourcesButton.Click += (_, _) => ShowMultiSelectPopup(
                "اختر جهات الوارد",
                _sources.Select(s => (s.Id, s.Name)).ToList(),
                _selectedSources,
                _sourcesButton,
                UpdateSourceButtonText);

            _advancedDrawer.Controls.Add(_deliveredField);
            _advancedDrawer.Controls.Add(_seenField);
            _advancedDrawer.Controls.Add(_presentationField);
            _advancedDrawer.Controls.Add(_fromField);
            _advancedDrawer.Controls.Add(_toField);
            _advancedDrawer.Controls.Add(_presetTodayBtn);
            _advancedDrawer.Controls.Add(_preset7DaysBtn);
            _advancedDrawer.Controls.Add(_presetMonthBtn);
            _advancedDrawer.Controls.Add(_branchesField);
            _advancedDrawer.Controls.Add(_sourcesField);

            // ---- Top bar: Search (with label) + Apply + Reset ----
            _searchInput = new UiInput
            {
                Height = FaxTheme.ControlHeight,
                AccessibleName = "الموضوع أو رقم القيد"
            };
            _searchField = new UiField("الموضوع أو رقم القيد", _searchInput);
            _searchInput.TextChanged += (_, _) =>
            {
                if (_suppressEvents)
                    return;
                RefreshFilterIndicators();
                _searchDebounceTimer.Stop();
                _searchDebounceTimer.Start();
            };
            _searchInput.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    _searchDebounceTimer.Stop();
                    NotifyChanged();
                }
                else if (e.KeyCode == Keys.Escape && !string.IsNullOrEmpty(_searchInput.Text))
                {
                    e.Handled = true;
                    _searchDebounceTimer.Stop();
                    _searchInput.Text = string.Empty;
                    NotifyChanged();
                }
            };

            _applyButton = new UiButton
            {
                Text = "تطبيق الفلترة",
                Variant = UiButtonVariant.Primary,
                Height = FaxTheme.ControlHeight
            };
            _applyButton.FitWidth(134, 26);
            _applyButton.Click += (_, _) =>
            {
                _searchDebounceTimer.Stop();
                NotifyChanged();
            };

            _toggleAdvancedButton = new UiButton
            {
                Text = "فلاتر متقدمة",
                IconGlyph = UiIcons.Sliders,
                Variant = UiButtonVariant.Outline,
                Height = FaxTheme.ControlHeight
            };
            _toggleAdvancedButton.FitWidth(138, 26);
            _toggleAdvancedButton.Click += (_, _) =>
            {
                _advancedExpanded = !_advancedExpanded;
                _advancedDrawer.Visible = _advancedExpanded;
                RefreshFilterIndicators();
                PerformPanelLayout();
            };

            _resetButton = new UiButton
            {
                Text = "مسح الفلترة",
                Variant = UiButtonVariant.Outline,
                Height = FaxTheme.ControlHeight
            };
            _resetButton.FitWidth(128, 26);
            _resetButton.Click += (_, _) =>
            {
                _searchDebounceTimer.Stop();
                Reset();
                NotifyChanged();
            };

            // ---- Quick filter chips ----
            _quickChipsPanel = new FlowLayoutPanel
            {
                RightToLeft = RightToLeft.Yes,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            _chipAll = CreateQuickChip("الكل", UiIcons.LayerGroup, () =>
            {
                Reset();
                NotifyChanged();
            });

            _chipToday = CreateQuickChip("اليوم", UiIcons.CalendarDays, () =>
            {
                var isActive = IsTodayActive();
                WithSuppressed(() =>
                {
                    if (isActive)
                    {
                        _fromDate.Checked = false;
                        _toDate.Checked = false;
                    }
                    else
                    {
                        _fromDate.Checked = true;
                        _fromDate.Value = DateTime.Today;
                        _toDate.Checked = true;
                        _toDate.Value = DateTime.Today;
                    }
                });
                NotifyChanged();
            });

            _chipLast7 = CreateQuickChip("آخر 7 أيام", UiIcons.Clock, () =>
            {
                var isActive = IsLast7DaysActive();
                WithSuppressed(() =>
                {
                    if (isActive)
                    {
                        _fromDate.Checked = false;
                        _toDate.Checked = false;
                    }
                    else
                    {
                        _fromDate.Checked = true;
                        _fromDate.Value = DateTime.Today.AddDays(-6);
                        _toDate.Checked = true;
                        _toDate.Value = DateTime.Today;
                    }
                });
                NotifyChanged();
            });

            _chipUndelivered = CreateQuickChip("لم يُسلَّم", UiIcons.Clock, () => ToggleDelivered(2));
            _chipDelivered = CreateQuickChip("تم التسليم", UiIcons.CircleCheck, () => ToggleDelivered(1));
            _chipUnseen = CreateQuickChip("لم تُشاهد", UiIcons.Eye, () => ToggleSeen(2));
            _chipPresentation = CreateQuickChip("له عرض شخصي", UiIcons.Users, () => TogglePresentation(1));

            _quickChipsPanel.Controls.Add(_chipAll);
            _quickChipsPanel.Controls.Add(_chipToday);
            _quickChipsPanel.Controls.Add(_chipLast7);
            _quickChipsPanel.Controls.Add(_chipUndelivered);
            _quickChipsPanel.Controls.Add(_chipDelivered);
            _quickChipsPanel.Controls.Add(_chipUnseen);
            _quickChipsPanel.Controls.Add(_chipPresentation);

            // ---- Active filter pills strip ----
            _activePillsTitle = new Label
            {
                AutoSize = true,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                Text = "الفلاتر النشطة:",
                Margin = new Padding(4, 6, 6, 0),
                UseMnemonic = false
            };

            _activePillsPanel = new FlowLayoutPanel
            {
                RightToLeft = RightToLeft.Yes,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = true,
                AutoSize = false,
                BackColor = Color.Transparent,
                Visible = false,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            Controls.Add(_searchField);
            Controls.Add(_applyButton);
            Controls.Add(_resetButton);
            Controls.Add(_quickChipsPanel);
            Controls.Add(_toggleAdvancedButton);
            Controls.Add(_activePillsPanel);
            Controls.Add(_advancedDrawer);

            UpdateBranchButtonText();
            UpdateSourceButtonText();
            RefreshFilterIndicators();
            PerformPanelLayout();
        }

        public event EventHandler<FaxFilter>? Changed;

        public void SetReferenceData(IReadOnlyList<Branch> branches, IReadOnlyList<Source> sources)
        {
            _branches.Clear();
            _branches.AddRange(branches);
            _selectedBranches.RemoveWhere(id => !_branches.Any(b => b.Id == id));

            _sources.Clear();
            _sources.AddRange(sources);
            _selectedSources.RemoveWhere(id => !_sources.Any(s => s.Id == id));

            UpdateBranchButtonText();
            UpdateSourceButtonText();
            RefreshFilterIndicators();
        }

        public FaxFilter BuildFilter()
        {
            var selectedBranchIds = _selectedBranches.Count > 0
                ? _branches.Where(b => _selectedBranches.Contains(b.Id)).Select(b => b.Id).ToList()
                : null;

            var selectedSourceIds = _selectedSources.Count > 0
                ? _sources.Where(s => _selectedSources.Contains(s.Id)).Select(s => s.Id).ToList()
                : null;

            return new FaxFilter(
                string.IsNullOrWhiteSpace(_searchInput.Text) ? null : _searchInput.Text.Trim(),
                _fromDate.Checked ? _fromDate.Value.Date : null,
                _toDate.Checked ? _toDate.Value.Date : null,
                selectedBranchIds,
                selectedSourceIds,
                ReadTriState(_deliveredIndex),
                ReadTriState(_seenIndex),
                ReadTriState(_presentationIndex));
        }

        public void Reset()
        {
            WithSuppressed(() =>
            {
                _searchInput.Text = string.Empty;
                _fromDate.Checked = false;
                _toDate.Checked = false;
                _deliveredIndex = 0;
                _seenIndex = 0;
                _presentationIndex = 0;
                _selectedBranches.Clear();
                _selectedSources.Clear();
                UpdateStatusButtons();
                UpdateBranchButtonText();
                UpdateSourceButtonText();
            });
            RefreshFilterIndicators();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            PerformPanelLayout();
        }

        private void PerformPanelLayout()
        {
            if (_layingOut || _searchField == null || _quickChipsPanel == null || _advancedDrawer == null)
                return;

            _layingOut = true;
            try
            {
                var left = Padding.Left;
                var right = ClientSize.Width - Padding.Right;
                var available = Math.Max(260, right - left);
                var y = Padding.Top;

                // ---- Line 1: Search field (right) + Apply & Reset (most left, aligned with textbox) ----
                var applyW = UiButton.MeasureIdealWidth(_applyButton.Text, _applyButton.Font, null, 24, 128);
                var resetW = UiButton.MeasureIdealWidth(_resetButton.Text, _resetButton.Font, null, 24, 122);
                var toggleW = UiButton.MeasureIdealWidth(_toggleAdvancedButton.Text, _toggleAdvancedButton.Font, UiIcons.Sliders, 24, 134);
                var row1ButtonsTotal = applyW + resetW + ColumnGap;

                if (available >= row1ButtonsTotal + 220)
                {
                    var searchW = available - row1ButtonsTotal - ColumnGap;
                    _searchField.SetBounds(right - searchW, y, searchW, FieldHeight);

                    // Pin "تطبيق الفلترة" and "مسح الفلترة" to the far left on the exact same line as the textbox.
                    var bx = left;
                    _resetButton.SetBounds(bx, y + 22, resetW, FaxTheme.ControlHeight);
                    bx += resetW + ColumnGap;
                    _applyButton.SetBounds(bx, y + 22, applyW, FaxTheme.ControlHeight);
                    y += FieldHeight + RowGap;
                }
                else
                {
                    // Narrow layout: search field full width, Apply & Reset underneath on the left.
                    _searchField.SetBounds(left, y, available, FieldHeight);
                    y += FieldHeight + 8;

                    var btnW = Math.Min(applyW, Math.Max(96, (available - 8) / 2));
                    var rstW = Math.Min(resetW, Math.Max(96, (available - 8) / 2));
                    _resetButton.SetBounds(left, y, rstW, FaxTheme.ControlHeight);
                    _applyButton.SetBounds(left + rstW + 8, y, btnW, FaxTheme.ControlHeight);
                    y += FaxTheme.ControlHeight + RowGap;
                }

                // ---- Line 2: Quick filter chips at the most right under the search box ----
                _quickChipsPanel.MaximumSize = new Size(available, 0);
                var chipsHeight = Math.Max(32, _quickChipsPanel.GetPreferredSize(new Size(available, 0)).Height);
                _quickChipsPanel.SetBounds(left, y, available, chipsHeight);
                y += chipsHeight + 8;

                // ---- Line 3: "فلاتر متقدمة" button directly under the quick chips (right side) ----
                _toggleAdvancedButton.SetBounds(right - toggleW, y, toggleW, FaxTheme.CompactControlHeight);

                if (_activePillsPanel.Visible)
                {
                    var pillsAvail = Math.Max(100, right - toggleW - 12 - left);
                    if (pillsAvail >= 180)
                    {
                        _activePillsPanel.MaximumSize = new Size(pillsAvail, 0);
                        var pillsH = Math.Max(30, _activePillsPanel.GetPreferredSize(new Size(pillsAvail, 0)).Height);
                        _activePillsPanel.SetBounds(left, y + Math.Max(0, (FaxTheme.CompactControlHeight - pillsH) / 2), pillsAvail, pillsH);
                        y += Math.Max(FaxTheme.CompactControlHeight, pillsH);
                    }
                    else
                    {
                        y += FaxTheme.CompactControlHeight + 6;
                        _activePillsPanel.MaximumSize = new Size(available, 0);
                        var pillsH = Math.Max(30, _activePillsPanel.GetPreferredSize(new Size(available, 0)).Height);
                        _activePillsPanel.SetBounds(left, y, available, pillsH);
                        y += pillsH;
                    }
                }
                else
                {
                    y += FaxTheme.CompactControlHeight;
                }

                // ---- Collapsible advanced drawer ----
                if (_advancedDrawer.Visible)
                {
                    y += 10;
                    var drawerHeight = LayoutAdvancedDrawer(available);
                    _advancedDrawer.SetBounds(left, y, available, drawerHeight);
                    y += drawerHeight;
                }

                var targetHeight = y + Padding.Bottom;
                if (Height != targetHeight)
                    Height = targetHeight;
            }
            finally
            {
                _layingOut = false;
            }
        }

        private int LayoutAdvancedDrawer(int outerWidth)
        {
            var padL = _advancedDrawer.Padding.Left;
            var padR = _advancedDrawer.Padding.Right;
            var padT = _advancedDrawer.Padding.Top;
            var padB = _advancedDrawer.Padding.Bottom;
            var innerW = Math.Max(220, outerWidth - padL - padR);
            var right = outerWidth - padR;
            var gap = 10;
            var y = padT;

            if (innerW >= 820)
            {
                // Row 1 inside drawer: 3 Status combos + Branches + Sources
                var colW = (innerW - gap * 4) / 5;
                var x = right;
                Place(_deliveredField, ref x, y, colW, FieldHeight, gap);
                Place(_seenField, ref x, y, colW, FieldHeight, gap);
                Place(_presentationField, ref x, y, colW, FieldHeight, gap);
                Place(_branchesField, ref x, y, colW, FieldHeight, gap);
                Place(_sourcesField, ref x, y, innerW - gap * 4 - colW * 4, FieldHeight, 0);
                y += FieldHeight + 8;

                // Row 2 inside drawer: From, To + quick date presets
                var dateW = 204;
                var presetW = 88;
                x = right;
                Place(_fromField, ref x, y, dateW, FieldHeight, gap);
                Place(_toField, ref x, y, dateW, FieldHeight, gap);
                Place(_presetTodayBtn, ref x, y + 22, presetW, 38, 6);
                Place(_preset7DaysBtn, ref x, y + 22, presetW, 38, 6);
                Place(_presetMonthBtn, ref x, y + 22, 98, 38, 0);
                y += FieldHeight;
            }
            else
            {
                // Compact 3-row layout inside drawer
                var col3 = Math.Max(70, (innerW - gap * 2) / 3);
                var x = right;
                Place(_deliveredField, ref x, y, col3, FieldHeight, gap);
                Place(_seenField, ref x, y, col3, FieldHeight, gap);
                Place(_presentationField, ref x, y, innerW - gap * 2 - col3 * 2, FieldHeight, 0);
                y += FieldHeight + 8;

                var col2 = Math.Max(100, (innerW - gap) / 2);
                x = right;
                Place(_branchesField, ref x, y, col2, FieldHeight, gap);
                Place(_sourcesField, ref x, y, innerW - gap - col2, FieldHeight, 0);
                y += FieldHeight + 8;

                x = right;
                var dateW = Math.Min(178, Math.Max(110, (innerW - gap) / 2));
                Place(_fromField, ref x, y, dateW, FieldHeight, gap);
                Place(_toField, ref x, y, Math.Min(dateW, Math.Max(100, innerW - gap - dateW)), FieldHeight, 0);
                y += FieldHeight + 8;

                x = right;
                var pW = Math.Min(98, Math.Max(72, (innerW - 12) / 3));
                Place(_presetTodayBtn, ref x, y, pW, 36, 6);
                Place(_preset7DaysBtn, ref x, y, pW, 36, 6);
                Place(_presetMonthBtn, ref x, y, Math.Min(104, pW + 10), 36, 0);
                y += 36;
            }

            return y + padB;
        }

        private void OnFilterControlChanged()
        {
            if (_suppressEvents)
                return;
            RefreshFilterIndicators();
            NotifyChanged();
        }

        private void NotifyChanged()
        {
            RefreshFilterIndicators();
            Changed?.Invoke(this, BuildFilter());
        }

        private void WithSuppressed(Action action)
        {
            var prev = _suppressEvents;
            _suppressEvents = true;
            try
            {
                action();
            }
            finally
            {
                _suppressEvents = prev;
            }
        }

        private void ToggleDelivered(int targetIndex)
        {
            _deliveredIndex = _deliveredIndex == targetIndex ? 0 : targetIndex;
            UpdateStatusButtons();
            NotifyChanged();
        }

        private void ToggleSeen(int targetIndex)
        {
            _seenIndex = _seenIndex == targetIndex ? 0 : targetIndex;
            UpdateStatusButtons();
            NotifyChanged();
        }

        private void TogglePresentation(int targetIndex)
        {
            _presentationIndex = _presentationIndex == targetIndex ? 0 : targetIndex;
            UpdateStatusButtons();
            NotifyChanged();
        }

        private void UpdateStatusButtons()
        {
            _deliveredButton.Text = DeliveredOptions[_deliveredIndex].Label;
            _deliveredButton.IconGlyph = _deliveredIndex == 0 ? UiIcons.PaperPlane : DeliveredOptions[_deliveredIndex].Glyph;
            _deliveredButton.Variant = _deliveredIndex == 0 ? UiButtonVariant.Outline : UiButtonVariant.Secondary;

            _seenButton.Text = SeenOptions[_seenIndex].Label;
            _seenButton.IconGlyph = _seenIndex == 0 ? UiIcons.Eye : SeenOptions[_seenIndex].Glyph;
            _seenButton.Variant = _seenIndex == 0 ? UiButtonVariant.Outline : UiButtonVariant.Secondary;

            _presentationButton.Text = PresentationOptions[_presentationIndex].Label;
            _presentationButton.IconGlyph = _presentationIndex == 0 ? UiIcons.Users : PresentationOptions[_presentationIndex].Glyph;
            _presentationButton.Variant = _presentationIndex == 0 ? UiButtonVariant.Outline : UiButtonVariant.Secondary;
        }

        private void SetDateRange(DateTime from, DateTime to)
        {
            WithSuppressed(() =>
            {
                _fromDate.Checked = true;
                _fromDate.Value = from;
                _toDate.Checked = true;
                _toDate.Value = to;
            });
            NotifyChanged();
        }

        private bool IsTodayActive() =>
            _fromDate.Checked && _toDate.Checked &&
            _fromDate.Value.Date == DateTime.Today &&
            _toDate.Value.Date == DateTime.Today;

        private bool IsLast7DaysActive() =>
            _fromDate.Checked && _toDate.Checked &&
            _fromDate.Value.Date == DateTime.Today.AddDays(-6) &&
            _toDate.Value.Date == DateTime.Today;

        private int CountActiveFilters()
        {
            var count = 0;
            if (!string.IsNullOrWhiteSpace(_searchInput.Text)) count++;
            if (_deliveredIndex > 0) count++;
            if (_seenIndex > 0) count++;
            if (_presentationIndex > 0) count++;
            if (_fromDate.Checked) count++;
            if (_toDate.Checked) count++;
            if (_selectedBranches.Count > 0) count++;
            if (_selectedSources.Count > 0) count++;
            return count;
        }

        private void RefreshFilterIndicators()
        {
            var totalActive = CountActiveFilters();
            var hasAny = totalActive > 0;

            // Update quick chip active states
            _chipAll.Active = !hasAny;
            _chipToday.Active = IsTodayActive();
            _chipLast7.Active = IsLast7DaysActive();
            _chipUndelivered.Active = _deliveredIndex == 2;
            _chipDelivered.Active = _deliveredIndex == 1;
            _chipUnseen.Active = _seenIndex == 2;
            _chipPresentation.Active = _presentationIndex == 1;

            // Update advanced toggle button text and highlight
            var advCount = 0;
            if (_deliveredIndex > 0) advCount++;
            if (_seenIndex > 0) advCount++;
            if (_presentationIndex > 0) advCount++;
            if (_fromDate.Checked) advCount++;
            if (_toDate.Checked) advCount++;
            if (_selectedBranches.Count > 0) advCount++;
            if (_selectedSources.Count > 0) advCount++;

            var prevToggleText = _toggleAdvancedButton.Text;
            _toggleAdvancedButton.Text = advCount > 0
                ? $"فلاتر متقدمة ({advCount})"
                : "فلاتر متقدمة";
            _toggleAdvancedButton.Variant = _advancedExpanded || advCount > 0
                ? UiButtonVariant.Secondary
                : UiButtonVariant.Outline;
            _toggleAdvancedButton.FitWidth(138, 26);

            // Reset button highlight
            _resetButton.Enabled = hasAny;

            // Rebuild dismissible active filter pills
            RebuildActivePills();

            if (!string.Equals(prevToggleText, _toggleAdvancedButton.Text, StringComparison.Ordinal))
                PerformPanelLayout();
        }

        private void RebuildActivePills()
        {
            _activePillsPanel.SuspendLayout();
            try
            {
                foreach (Control c in _activePillsPanel.Controls.Cast<Control>().ToList())
                {
                    if (!ReferenceEquals(c, _activePillsTitle))
                    {
                        _activePillsPanel.Controls.Remove(c);
                        c.Dispose();
                    }
                }

                if (!_activePillsPanel.Controls.Contains(_activePillsTitle))
                    _activePillsPanel.Controls.Add(_activePillsTitle);

                var pillsAdded = 0;

                void AddPill(string text, Action onRemove)
                {
                    var pill = new ActiveFilterPill(text);
                    pill.RemoveClicked += (_, _) =>
                    {
                        onRemove();
                        NotifyChanged();
                    };
                    _activePillsPanel.Controls.Add(pill);
                    pillsAdded++;
                }

                if (!string.IsNullOrWhiteSpace(_searchInput.Text))
                {
                    AddPill($"بحث: {_searchInput.Text.Trim()}", () => WithSuppressed(() => _searchInput.Text = string.Empty));
                }

                if (_deliveredIndex > 0)
                {
                    AddPill($"التسليم: {DeliveredOptions[_deliveredIndex].Label}", () =>
                    {
                        _deliveredIndex = 0;
                        UpdateStatusButtons();
                    });
                }

                if (_seenIndex > 0)
                {
                    AddPill($"المشاهدة: {SeenOptions[_seenIndex].Label}", () =>
                    {
                        _seenIndex = 0;
                        UpdateStatusButtons();
                    });
                }

                if (_presentationIndex > 0)
                {
                    AddPill($"العرض: {PresentationOptions[_presentationIndex].Label}", () =>
                    {
                        _presentationIndex = 0;
                        UpdateStatusButtons();
                    });
                }

                if (_fromDate.Checked)
                {
                    AddPill($"تم تسليمه من: {_fromDate.Value:yyyy-MM-dd}", () => WithSuppressed(() => _fromDate.Checked = false));
                }

                if (_toDate.Checked)
                {
                    AddPill($"إلى: {_toDate.Value:yyyy-MM-dd}", () => WithSuppressed(() => _toDate.Checked = false));
                }

                if (_selectedBranches.Count > 0)
                {
                    var names = _branches.Where(b => _selectedBranches.Contains(b.Id)).Select(b => b.Name).ToList();
                    var summary = names.Count <= 2 ? string.Join("، ", names) : $"{names.Count} أفرع";
                    AddPill($"الأفرع: {summary}", () => WithSuppressed(() =>
                    {
                        _selectedBranches.Clear();
                        UpdateBranchButtonText();
                    }));
                }

                if (_selectedSources.Count > 0)
                {
                    var names = _sources.Where(s => _selectedSources.Contains(s.Id)).Select(s => s.Name).ToList();
                    var summary = names.Count <= 2 ? string.Join("، ", names) : $"{names.Count} جهات";
                    AddPill($"الوارد: {summary}", () => WithSuppressed(() =>
                    {
                        _selectedSources.Clear();
                        UpdateSourceButtonText();
                    }));
                }

                var shouldShow = pillsAdded > 0;
                if (_activePillsPanel.Visible != shouldShow)
                {
                    _activePillsPanel.Visible = shouldShow;
                    PerformPanelLayout();
                }
            }
            finally
            {
                _activePillsPanel.ResumeLayout(true);
            }
        }

        private static void Place(Control control, ref int right, int y, int width, int height, int gap)
        {
            control.SetBounds(right - width, y, width, height);
            right -= width + gap;
        }

        private static bool? ReadTriState(int index) => index switch
        {
            1 => true,
            2 => false,
            _ => null
        };

        private static UiButton CreateMultiSelectButton(string text, string accessibleName) => new UiButton
        {
            Text = text,
            Variant = UiButtonVariant.Outline,
            Height = FaxTheme.ControlHeight,
            AccessibleName = accessibleName
        };

        private static UiButton CreatePresetButton(string text, Action onClick)
        {
            var btn = new UiButton
            {
                Text = text,
                Variant = UiButtonVariant.Outline,
                Height = 38
            };
            btn.Click += (_, _) => onClick();
            return btn;
        }

        private static QuickChipButton CreateQuickChip(string text, string glyph, Action onClick)
        {
            var chip = new QuickChipButton(text, glyph);
            chip.Click += (_, _) => onClick();
            return chip;
        }

        private void ShowSingleSelectPopup(
            string title,
            IReadOnlyList<(string Label, string Glyph)> options,
            int selectedIndex,
            Control owner,
            Action<int> onSelected)
        {
            if (_activePopup != null)
            {
                var old = _activePopup;
                _activePopup = null;
                if (!old.IsDisposed)
                    old.Close();
            }

            var popupWidth = Math.Max(220, owner.Width);
            var popup = new SingleSelectPopup(title, options, selectedIndex, popupWidth, idx =>
            {
                onSelected(idx);
            });
            popup.Closed += (_, _) =>
            {
                if (ReferenceEquals(_activePopup, popup))
                    _activePopup = null;
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (!popup.IsDisposed)
                            popup.Dispose();
                    }));
                }
            };
            _activePopup = popup;

            var screenPoint = owner.PointToScreen(new Point(owner.Width - popupWidth, owner.Height + 4));
            var workArea = Screen.FromControl(owner).WorkingArea;
            if (screenPoint.X < workArea.Left + 8)
                screenPoint.X = workArea.Left + 8;
            if (screenPoint.X + popupWidth > workArea.Right - 8)
                screenPoint.X = Math.Max(workArea.Left + 8, workArea.Right - popupWidth - 8);
            if (screenPoint.Y + popup.Height > workArea.Bottom - 8)
                screenPoint.Y = Math.Max(workArea.Top + 8, owner.PointToScreen(Point.Empty).Y - popup.Height - 4);

            popup.Show(screenPoint);
        }

        private void ShowMultiSelectPopup(
            string title,
            IReadOnlyList<(int Id, string Name)> items,
            HashSet<int> selected,
            Control owner,
            Action refreshLabel)
        {
            if (_activePopup != null)
            {
                var old = _activePopup;
                _activePopup = null;
                if (!old.IsDisposed)
                    old.Close();
            }

            var popupWidth = Math.Max(268, owner.Width);
            var popup = new MultiSelectPopup(title, items, selected, popupWidth, () =>
            {
                refreshLabel();
                OnFilterControlChanged();
            });
            popup.Closed += (_, _) =>
            {
                if (ReferenceEquals(_activePopup, popup))
                    _activePopup = null;
                // Defer disposal until WinForms finishes unwinding ModalMenuFilter & button click events.
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (!popup.IsDisposed)
                            popup.Dispose();
                    }));
                }
            };
            _activePopup = popup;

            // Align popup flush below the trigger button (keeping it on-screen).
            var screenPoint = owner.PointToScreen(new Point(owner.Width - popupWidth, owner.Height + 4));
            var workArea = Screen.FromControl(owner).WorkingArea;
            if (screenPoint.X < workArea.Left + 8)
                screenPoint.X = workArea.Left + 8;
            if (screenPoint.X + popupWidth > workArea.Right - 8)
                screenPoint.X = Math.Max(workArea.Left + 8, workArea.Right - popupWidth - 8);
            if (screenPoint.Y + popup.Height > workArea.Bottom - 8)
                screenPoint.Y = Math.Max(workArea.Top + 8, owner.PointToScreen(Point.Empty).Y - popup.Height - 4);

            popup.Show(screenPoint);
        }

        private void UpdateBranchButtonText()
        {
            _branchesButton.Text = _selectedBranches.Count == 0
                ? "كل الأفرع"
                : $"{_selectedBranches.Count} محدد";
        }

        private void UpdateSourceButtonText()
        {
            _sourcesButton.Text = _selectedSources.Count == 0
                ? "كل الجهات"
                : $"{_selectedSources.Count} محدد";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _searchDebounceTimer.Stop();
                _searchDebounceTimer.Dispose();
                _activePopup?.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---- Modern single-select dropdown popup (matches MultiSelectPopup) ----
        private sealed class SingleSelectPopup : ToolStripDropDown
        {
            public SingleSelectPopup(
                string title,
                IReadOnlyList<(string Label, string Glyph)> options,
                int selectedIndex,
                int width,
                Action<int> onSelected)
            {
                var popupWidth = Math.Max(220, width);

                AutoSize = true;
                DropShadowEnabled = true;
                Margin = Padding.Empty;
                Padding = Padding.Empty;
                BackColor = FaxTheme.Surface;
                RightToLeft = RightToLeft.Yes;

                const int headerH = 40;
                const int rowH = 38;
                var listH = Math.Max(1, options.Count) * (rowH + 2) + 8;
                var totalH = headerH + listH + 2;

                var container = new Panel
                {
                    RightToLeft = RightToLeft.Yes,
                    BackColor = FaxTheme.Surface,
                    Size = new Size(popupWidth, totalH),
                    Padding = new Padding(1)
                };
                container.Paint += (_, e) =>
                {
                    using var pen = new Pen(FaxTheme.BorderStrong, 1f);
                    e.Graphics.DrawRectangle(pen, 0, 0, container.Width - 1, container.Height - 1);
                };

                var header = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = headerH,
                    BackColor = FaxTheme.Secondary,
                    Padding = new Padding(12, 0, 12, 0)
                };
                var titleLabel = new Label
                {
                    Dock = DockStyle.Fill,
                    Font = FaxTheme.BodyBold,
                    ForeColor = FaxTheme.SidebarText,
                    Text = title,
                    TextAlign = ContentAlignment.MiddleLeft,
                    UseMnemonic = false
                };
                header.Controls.Add(titleLabel);

                var listPanel = new Panel
                {
                    Dock = DockStyle.Fill,
                    BackColor = FaxTheme.Surface,
                    Padding = new Padding(6, 4, 6, 4)
                };

                var y = 4;
                for (var i = 0; i < options.Count; i++)
                {
                    var idx = i;
                    var opt = options[i];
                    var row = new OptionRow(opt.Label, opt.Glyph, i == selectedIndex)
                    {
                        Location = new Point(6, y),
                        Size = new Size(Math.Max(120, popupWidth - 14), rowH)
                    };
                    row.Click += (_, _) =>
                    {
                        onSelected(idx);
                        if (!IsDisposed && IsHandleCreated)
                            BeginInvoke((Action)(() => { if (!IsDisposed) Close(); }));
                        else if (!IsDisposed)
                            Close();
                    };
                    listPanel.Controls.Add(row);
                    y += rowH + 2;
                }

                container.Controls.Add(listPanel);
                container.Controls.Add(header);

                var host = new ToolStripControlHost(container)
                {
                    Margin = Padding.Empty,
                    Padding = Padding.Empty,
                    AutoSize = false,
                    Size = container.Size
                };
                Items.Add(host);
            }

            private sealed class OptionRow : Control
            {
                private readonly string _glyph;
                private readonly bool _selected;
                private bool _hovered;

                public OptionRow(string text, string glyph, bool selected)
                {
                    SetStyle(
                        ControlStyles.AllPaintingInWmPaint |
                        ControlStyles.OptimizedDoubleBuffer |
                        ControlStyles.ResizeRedraw |
                        ControlStyles.UserPaint,
                        true);
                    RightToLeft = RightToLeft.Yes;
                    Font = FaxTheme.Body;
                    Text = text;
                    _glyph = glyph;
                    _selected = selected;
                    Cursor = Cursors.Hand;
                }

                protected override void OnMouseEnter(EventArgs e)
                {
                    base.OnMouseEnter(e);
                    _hovered = true;
                    Invalidate();
                }

                protected override void OnMouseLeave(EventArgs e)
                {
                    base.OnMouseLeave(e);
                    _hovered = false;
                    Invalidate();
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(FaxTheme.Surface);

                    var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                    if (_selected || _hovered)
                    {
                        var back = _selected && _hovered
                            ? Color.FromArgb(228, 211, 189)
                            : FaxTheme.PrimarySoft;
                        using var bgPath = FaxTheme.CreateRoundedRect(rect, 7);
                        using var bgBrush = new SolidBrush(back);
                        g.FillPath(bgBrush, bgPath);
                    }

                    // Radio indicator on the right (RTL start)
                    const int outer = 16;
                    var radioRect = new Rectangle(
                        rect.Right - outer - 10,
                        rect.Top + (rect.Height - outer) / 2,
                        outer,
                        outer);
                    using (var pen = new Pen(_selected || _hovered ? FaxTheme.Primary : FaxTheme.BorderStrong, 1.5f))
                        g.DrawEllipse(pen, radioRect);
                    if (_selected)
                    {
                        var inner = new Rectangle(radioRect.X + 4, radioRect.Y + 4, outer - 8, outer - 8);
                        using var dot = new SolidBrush(FaxTheme.Primary);
                        g.FillEllipse(dot, inner);
                    }

                    // Icon next to radio indicator
                    var iconRect = new Rectangle(radioRect.Left - 26, rect.Top, 20, rect.Height);
                    UiIcons.DrawGlyph(g, _glyph, 10f, iconRect, _selected ? FaxTheme.Primary : FaxTheme.MutedForeground);

                    // Option text
                    var textRect = new Rectangle(
                        rect.Left + 8,
                        rect.Top,
                        Math.Max(1, iconRect.Left - rect.Left - 14),
                        rect.Height);
                    TextRenderer.DrawText(
                        g,
                        Text,
                        _selected ? FaxTheme.BodyBold : FaxTheme.Body,
                        textRect,
                        _selected ? FaxTheme.Primary : FaxTheme.Foreground,
                        TextFormatFlags.Right |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.EndEllipsis |
                        TextFormatFlags.RightToLeft |
                        TextFormatFlags.NoPrefix);
                }
            }
        }

        // ---- Modern searchable multi-select dropdown popup ----
        private sealed class MultiSelectPopup : ToolStripDropDown
        {
            private readonly IReadOnlyList<(int Id, string Name)> _allItems;
            private readonly HashSet<int> _selected;
            private readonly Action _onChanged;
            private readonly Panel _listPanel;
            private readonly Label _countBadge;
            private readonly UiInput? _searchBox;
            private readonly int _popupWidth;

            public MultiSelectPopup(
                string title,
                IReadOnlyList<(int Id, string Name)> items,
                HashSet<int> selected,
                int width,
                Action onChanged)
            {
                _allItems = items;
                _selected = selected;
                _onChanged = onChanged;
                _popupWidth = Math.Max(268, width);

                AutoSize = true;
                DropShadowEnabled = true;
                Margin = Padding.Empty;
                Padding = Padding.Empty;
                BackColor = FaxTheme.Surface;
                RightToLeft = RightToLeft.Yes;

                var showSearch = items.Count >= 5;
                var visibleCount = Math.Max(1, Math.Min(6, items.Count));
                var listHeight = items.Count == 0 ? 54 : visibleCount * 38 + 4;
                const int headerH = 42;
                var searchH = showSearch ? 46 : 0;
                const int footerH = 48;
                var totalH = headerH + searchH + listHeight + footerH + 2;

                var container = new Panel
                {
                    RightToLeft = RightToLeft.Yes,
                    BackColor = FaxTheme.Surface,
                    Size = new Size(_popupWidth, totalH),
                    Padding = new Padding(1)
                };
                container.Paint += (_, e) =>
                {
                    using var pen = new Pen(FaxTheme.BorderStrong, 1f);
                    e.Graphics.DrawRectangle(pen, 0, 0, container.Width - 1, container.Height - 1);
                };

                // Header with title + count pill
                var header = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = headerH,
                    BackColor = FaxTheme.Secondary,
                    Padding = new Padding(12, 0, 12, 0)
                };
                var titleLabel = new Label
                {
                    Dock = DockStyle.Fill,
                    Font = FaxTheme.BodyBold,
                    ForeColor = FaxTheme.SidebarText,
                    Text = title,
                    TextAlign = ContentAlignment.MiddleLeft,
                    UseMnemonic = false
                };
                _countBadge = new Label
                {
                    Dock = DockStyle.Left,
                    AutoSize = false,
                    Width = 68,
                    Font = FaxTheme.CaptionBold,
                    ForeColor = FaxTheme.SidebarText,
                    TextAlign = ContentAlignment.MiddleCenter,
                    UseMnemonic = false
                };
                header.Controls.Add(titleLabel);
                header.Controls.Add(_countBadge);

                // Optional live search row for longer lists
                Panel? searchWrap = null;
                if (showSearch)
                {
                    searchWrap = new Panel
                    {
                        Dock = DockStyle.Top,
                        Height = searchH,
                        BackColor = FaxTheme.SurfaceMuted,
                        Padding = new Padding(10, 6, 10, 6)
                    };
                    _searchBox = new UiInput
                    {
                        Dock = DockStyle.Fill,
                        AccessibleName = "بحث في القائمة"
                    };
                    _searchBox.TextChanged += (_, _) => RebuildItems(_searchBox.Text);
                    searchWrap.Controls.Add(_searchBox);
                }

                // Footer with Select All / Clear / Done
                var footer = new Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = footerH,
                    BackColor = FaxTheme.SurfaceMuted,
                    Padding = new Padding(10, 6, 10, 6)
                };
                footer.Paint += (_, e) =>
                {
                    using var pen = new Pen(FaxTheme.Border, 1f);
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
                };

                var doneBtn = new UiButton
                {
                    Text = "تم",
                    Variant = UiButtonVariant.Primary,
                    Height = 34,
                    Width = 74,
                    Dock = DockStyle.Left
                };
                doneBtn.Click += (_, _) =>
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke((Action)(() => { if (!IsDisposed) Close(); }));
                    else if (!IsDisposed)
                        Close();
                };

                var actionFlow = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    RightToLeft = RightToLeft.Yes,
                    FlowDirection = FlowDirection.RightToLeft,
                    WrapContents = false,
                    BackColor = Color.Transparent,
                    Padding = new Padding(0, 1, 0, 0)
                };

                var selectAllBtn = CreateLinkButton("تحديد الكل", FaxTheme.Primary, () =>
                {
                    foreach (var it in _allItems)
                        _selected.Add(it.Id);
                    RebuildItems(_searchBox?.Text);
                    UpdateCount();
                    _onChanged();
                });
                selectAllBtn.Enabled = items.Count > 0;

                var clearBtn = CreateLinkButton("مسح", FaxTheme.DangerText, () =>
                {
                    _selected.Clear();
                    RebuildItems(_searchBox?.Text);
                    UpdateCount();
                    _onChanged();
                });
                clearBtn.Enabled = items.Count > 0;

                actionFlow.Controls.Add(selectAllBtn);
                actionFlow.Controls.Add(clearBtn);

                footer.Controls.Add(actionFlow);
                footer.Controls.Add(doneBtn);

                // Scrollable items panel
                _listPanel = new Panel
                {
                    Dock = DockStyle.Fill,
                    AutoScroll = true,
                    BackColor = FaxTheme.Surface,
                    Padding = new Padding(4, 2, 4, 2)
                };

                container.Controls.Add(_listPanel);
                if (searchWrap != null)
                    container.Controls.Add(searchWrap);
                container.Controls.Add(header);
                container.Controls.Add(footer);

                var host = new ToolStripControlHost(container)
                {
                    Margin = Padding.Empty,
                    Padding = Padding.Empty,
                    AutoSize = false,
                    Size = container.Size
                };
                Items.Add(host);

                UpdateCount();
                RebuildItems(null);
            }

            private static Button CreateLinkButton(string text, Color foreColor, Action onClick)
            {
                var btn = new Button
                {
                    Text = text,
                    AutoSize = true,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.Transparent,
                    ForeColor = foreColor,
                    Font = FaxTheme.CaptionBold,
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0, 2, 4, 0),
                    Padding = new Padding(6, 2, 6, 2)
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = FaxTheme.PrimarySoft;
                btn.FlatAppearance.MouseDownBackColor = FaxTheme.Border;
                btn.Click += (_, _) => onClick();
                return btn;
            }

            private void UpdateCount()
            {
                _countBadge.Text = _allItems.Count == 0
                    ? "0"
                    : $"{_selected.Count} / {_allItems.Count}";
            }

            private void RebuildItems(string? query)
            {
                _listPanel.SuspendLayout();
                try
                {
                    foreach (Control c in _listPanel.Controls.Cast<Control>().ToList())
                    {
                        _listPanel.Controls.Remove(c);
                        c.Dispose();
                    }

                    var trimmed = (query ?? string.Empty).Trim();
                    var filtered = string.IsNullOrEmpty(trimmed)
                        ? _allItems
                        : _allItems.Where(i => i.Name.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

                    if (filtered.Count == 0)
                    {
                        var empty = new Label
                        {
                            Dock = DockStyle.Top,
                            Height = 46,
                            Font = FaxTheme.Body,
                            ForeColor = FaxTheme.MutedForeground,
                            Text = _allItems.Count == 0 ? "لا توجد عناصر متاحة" : "لا توجد نتائج مطابقة",
                            TextAlign = ContentAlignment.MiddleCenter,
                            UseMnemonic = false
                        };
                        _listPanel.Controls.Add(empty);
                        return;
                    }

                    var rowWidth = Math.Max(120, _popupWidth - 14 - (filtered.Count > 6 ? SystemInformation.VerticalScrollBarWidth : 0));
                    var y = 2;
                    foreach (var item in filtered)
                    {
                        var captured = item;
                        var row = new CheckRow(captured.Name, _selected.Contains(captured.Id))
                        {
                            Location = new Point(4, y),
                            Size = new Size(rowWidth, 36)
                        };
                        row.Toggled += (_, isChecked) =>
                        {
                            if (isChecked)
                                _selected.Add(captured.Id);
                            else
                                _selected.Remove(captured.Id);
                            UpdateCount();
                            _onChanged();
                        };
                        _listPanel.Controls.Add(row);
                        y += 38;
                    }
                }
                finally
                {
                    _listPanel.ResumeLayout(true);
                }
            }

            private sealed class CheckRow : Control
            {
                private bool _checked;
                private bool _hovered;

                public CheckRow(string text, bool isChecked)
                {
                    SetStyle(
                        ControlStyles.AllPaintingInWmPaint |
                        ControlStyles.OptimizedDoubleBuffer |
                        ControlStyles.ResizeRedraw |
                        ControlStyles.UserPaint,
                        true);
                    RightToLeft = RightToLeft.Yes;
                    Font = FaxTheme.Body;
                    Text = text;
                    _checked = isChecked;
                    Cursor = Cursors.Hand;
                }

                public event EventHandler<bool>? Toggled;

                protected override void OnMouseEnter(EventArgs e)
                {
                    base.OnMouseEnter(e);
                    _hovered = true;
                    Invalidate();
                }

                protected override void OnMouseLeave(EventArgs e)
                {
                    base.OnMouseLeave(e);
                    _hovered = false;
                    Invalidate();
                }

                protected override void OnClick(EventArgs e)
                {
                    base.OnClick(e);
                    _checked = !_checked;
                    Invalidate();
                    Toggled?.Invoke(this, _checked);
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(FaxTheme.Surface);

                    var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                    if (_checked || _hovered)
                    {
                        var back = _checked && _hovered
                            ? Color.FromArgb(228, 211, 189)
                            : FaxTheme.PrimarySoft;
                        using var bgPath = FaxTheme.CreateRoundedRect(rect, 7);
                        using var bgBrush = new SolidBrush(back);
                        g.FillPath(bgBrush, bgPath);
                    }

                    // Rounded checkbox on the right edge (RTL start)
                    const int boxSize = 18;
                    var boxRect = new Rectangle(
                        rect.Right - boxSize - 10,
                        rect.Top + (rect.Height - boxSize) / 2,
                        boxSize,
                        boxSize);

                    using (var boxPath = FaxTheme.CreateRoundedRect(boxRect, 5))
                    {
                        if (_checked)
                        {
                            using var fill = new SolidBrush(FaxTheme.Primary);
                            g.FillPath(fill, boxPath);
                            using var pen = new Pen(FaxTheme.SidebarText, 2f)
                            {
                                StartCap = LineCap.Round,
                                EndCap = LineCap.Round,
                                LineJoin = LineJoin.Round
                            };
                            g.DrawLines(pen, new[]
                            {
                                new Point(boxRect.Left + 4, boxRect.Top + 9),
                                new Point(boxRect.Left + 7, boxRect.Top + 12),
                                new Point(boxRect.Left + 14, boxRect.Top + 5)
                            });
                        }
                        else
                        {
                            using var fill = new SolidBrush(FaxTheme.InputBack);
                            g.FillPath(fill, boxPath);
                            using var pen = new Pen(_hovered ? FaxTheme.Primary : FaxTheme.BorderStrong, 1.5f);
                            g.DrawPath(pen, boxPath);
                        }
                    }

                    var textRect = new Rectangle(
                        rect.Left + 8,
                        rect.Top,
                        Math.Max(1, boxRect.Left - rect.Left - 16),
                        rect.Height);
                    TextRenderer.DrawText(
                        g,
                        Text,
                        _checked ? FaxTheme.BodyBold : FaxTheme.Body,
                        textRect,
                        _checked ? FaxTheme.Primary : FaxTheme.Foreground,
                        TextFormatFlags.Right |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.EndEllipsis |
                        TextFormatFlags.RightToLeft |
                        TextFormatFlags.NoPrefix);
                }
            }
        }

        // ---- Custom compact quick filter chip ----
        private sealed class QuickChipButton : Control
        {
            private readonly string _glyph;
            private bool _active;
            private bool _hovered;
            private bool _pressed;

            public QuickChipButton(string text, string glyph)
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.Selectable |
                    ControlStyles.UserPaint,
                    true);

                _glyph = glyph;
                RightToLeft = RightToLeft.Yes;
                Font = FaxTheme.CaptionBold;
                Text = text;
                Cursor = Cursors.Hand;
                Margin = new Padding(0, 2, 6, 2);

                var textW = TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft).Width;
                var iconW = string.IsNullOrEmpty(glyph) ? 0 : 18;
                Size = new Size(Math.Max(68, textW + iconW + 24), 30);
            }

            public bool Active
            {
                get => _active;
                set
                {
                    if (_active == value) return;
                    _active = value;
                    Invalidate();
                }
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                _pressed = false;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left)
                {
                    _pressed = true;
                    Invalidate();
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                _pressed = false;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

                var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                Color back, fore, border;
                if (_active || _pressed)
                {
                    back = _pressed ? FaxTheme.ActivePressed : FaxTheme.Active;
                    fore = FaxTheme.SidebarText;
                    border = back;
                }
                else if (_hovered)
                {
                    back = FaxTheme.PrimarySoft;
                    fore = FaxTheme.Primary;
                    border = FaxTheme.Primary;
                }
                else
                {
                    back = FaxTheme.InputBack;
                    fore = FaxTheme.Foreground;
                    border = FaxTheme.InputBorder;
                }

                using (var path = FaxTheme.CreateRoundedRect(rect, rect.Height / 2))
                {
                    using var fill = new SolidBrush(back);
                    g.FillPath(fill, path);
                    using var pen = new Pen(border, 1f);
                    g.DrawPath(pen, path);
                }

                const int iconSize = 14;
                const int gap = 5;
                var textW = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft).Width;
                var totalW = textW + (string.IsNullOrEmpty(_glyph) ? 0 : iconSize + gap);
                var startX = rect.Left + (rect.Width - totalW) / 2;

                if (!string.IsNullOrEmpty(_glyph))
                {
                    var iconRect = new Rectangle(startX + totalW - iconSize, rect.Y, iconSize, rect.Height);
                    UiIcons.DrawGlyph(g, _glyph, 8.8f, iconRect, fore);
                }

                var textRect = new Rectangle(startX, rect.Y, Math.Max(1, textW), rect.Height);
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    textRect,
                    fore,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.RightToLeft |
                    TextFormatFlags.NoPrefix);
            }
        }

        // ---- Dismissible active filter pill ----
        private sealed class ActiveFilterPill : Control
        {
            private bool _hoverClose;

            public ActiveFilterPill(string text)
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.UserPaint,
                    true);

                RightToLeft = RightToLeft.Yes;
                Font = FaxTheme.Caption;
                Text = text;
                Cursor = Cursors.Hand;
                Margin = new Padding(0, 2, 6, 2);

                var textW = TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft).Width;
                Size = new Size(Math.Min(260, Math.Max(78, textW + 34)), 26);
            }

            public event EventHandler? RemoveClicked;

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hoverClose = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoverClose = false;
                Invalidate();
            }

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                RemoveClicked?.Invoke(this, EventArgs.Empty);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

                var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                var back = _hoverClose ? FaxTheme.DangerSoft : FaxTheme.PrimarySoft;
                var border = _hoverClose ? FaxTheme.DangerBorder : FaxTheme.BorderStrong;
                var fore = _hoverClose ? FaxTheme.DangerText : FaxTheme.Primary;

                using (var path = FaxTheme.CreateRoundedRect(rect, rect.Height / 2))
                {
                    using var fill = new SolidBrush(back);
                    g.FillPath(fill, path);
                    using var pen = new Pen(border, 1f);
                    g.DrawPath(pen, path);
                }

                var closeRect = new Rectangle(rect.Left + 6, rect.Top, 16, rect.Height);
                UiIcons.DrawGlyph(g, UiIcons.Xmark, 8f, closeRect, fore);

                var textRect = new Rectangle(closeRect.Right + 2, rect.Top, Math.Max(1, rect.Right - closeRect.Right - 10), rect.Height);
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    textRect,
                    fore,
                    TextFormatFlags.Right |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis |
                    TextFormatFlags.RightToLeft |
                    TextFormatFlags.NoPrefix);
            }
        }
    }
}
