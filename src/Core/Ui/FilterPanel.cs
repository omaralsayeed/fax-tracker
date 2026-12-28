using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui
{
    public sealed class FilterPanel : UiCard
    {
        private readonly UiField _searchField;
        private readonly UiInput _searchInput;
        private readonly UiField _deliveredField;
        private readonly UiComboBox _deliveredCombo;
        private readonly UiField _seenField;
        private readonly UiComboBox _seenCombo;
        private readonly UiField _presentationField;
        private readonly UiComboBox _presentationCombo;
        private readonly UiField _fromField;
        private readonly UiDatePicker _fromDate;
        private readonly UiField _toField;
        private readonly UiDatePicker _toDate;
        private readonly UiField _branchesField;
        private readonly UiButton _branchesButton;
        private readonly UiField _sourcesField;
        private readonly UiButton _sourcesButton;
        private readonly UiButton _applyButton;
        private readonly UiButton _resetButton;
        private readonly ContextMenuStrip _branchesMenu;
        private readonly ContextMenuStrip _sourcesMenu;

        private readonly List<Branch> _branches = new List<Branch>();
        private readonly List<Source> _sources = new List<Source>();
        private readonly HashSet<int> _selectedBranches = new HashSet<int>();
        private readonly HashSet<int> _selectedSources = new HashSet<int>();

        private const int FieldHeight = 62;
        private const int RowGap = 8;
        private const int ColumnGap = 10;

        public FilterPanel()
        {
            Dock = DockStyle.Top;
            AutoSize = false;
            Height = 10 + FieldHeight + RowGap + FieldHeight + 10;
            Padding = new Padding(12, 10, 12, 10);
            Margin = new Padding(0, 0, 0, FaxTheme.Space3);

            _searchInput = new UiInput { AccessibleName = "بحث بالموضوع أو رقم القيد" };
            _searchInput.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    Changed?.Invoke(this, BuildFilter());
                }
            };
            _searchField = new UiField("بحث (الموضوع أو رقم القيد)", _searchInput);

            _deliveredCombo = CreateTriStateCombo("الكل", "تم التسليم", "لم يُسلَّم");
            _deliveredField = new UiField("حالة التسليم", _deliveredCombo);

            _seenCombo = CreateTriStateCombo("الكل", "تمت المشاهدة", "لم تُشاهد");
            _seenField = new UiField("حالة المشاهدة", _seenCombo);

            _presentationCombo = CreateTriStateCombo("الكل", "له عرض شخصي", "بدون عرض");
            _presentationField = new UiField("العرض الشخصي", _presentationCombo);

            _fromDate = new UiDatePicker
            {
                ShowCheckBox = true,
                Checked = false,
                Value = DateTime.Today.AddDays(-30),
                AccessibleName = "من تاريخ"
            };
            _fromField = new UiField("من تاريخ", _fromDate);

            _toDate = new UiDatePicker
            {
                ShowCheckBox = true,
                Checked = false,
                Value = DateTime.Today,
                AccessibleName = "إلى تاريخ"
            };
            _toField = new UiField("إلى تاريخ", _toDate);

            _branchesButton = CreateMultiSelectButton("الكل", "اختر الأفرع");
            _branchesField = new UiField("الأفرع", _branchesButton);
            _branchesMenu = CreateFilterMenu();
            _branchesButton.Click += (_, _) => ShowMultiSelectMenu(_branchesMenu, _branches, _selectedBranches, _branchesButton, UpdateBranchButtonText);

            _sourcesButton = CreateMultiSelectButton("الكل", "اختر جهات الوارد");
            _sourcesField = new UiField("جهات الوارد", _sourcesButton);
            _sourcesMenu = CreateFilterMenu();
            _sourcesButton.Click += (_, _) => ShowMultiSelectMenu(_sourcesMenu, _sources, _selectedSources, _sourcesButton, UpdateSourceButtonText);

            _applyButton = new UiButton
            {
                Text = "تطبيق الفلاتر",
                Variant = UiButtonVariant.Primary,
                Height = FaxTheme.ControlHeight
            };
            _applyButton.Click += (_, _) => Changed?.Invoke(this, BuildFilter());

            _resetButton = new UiButton
            {
                Text = "مسح الفلاتر",
                Variant = UiButtonVariant.Outline,
                Height = FaxTheme.ControlHeight
            };
            _resetButton.Click += (_, _) =>
            {
                Reset();
                Changed?.Invoke(this, BuildFilter());
            };

            Controls.Add(_searchField);
            Controls.Add(_deliveredField);
            Controls.Add(_seenField);
            Controls.Add(_presentationField);
            Controls.Add(_fromField);
            Controls.Add(_toField);
            Controls.Add(_branchesField);
            Controls.Add(_sourcesField);
            Controls.Add(_applyButton);
            Controls.Add(_resetButton);

            UpdateBranchButtonText();
            UpdateSourceButtonText();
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
                ReadTriState(_deliveredCombo),
                ReadTriState(_seenCombo),
                ReadTriState(_presentationCombo));
        }

        public void Reset()
        {
            _searchInput.Text = string.Empty;
            _fromDate.Checked = false;
            _toDate.Checked = false;
            _deliveredCombo.SelectedIndex = 0;
            _seenCombo.SelectedIndex = 0;
            _presentationCombo.SelectedIndex = 0;
            _selectedBranches.Clear();
            _selectedSources.Clear();
            UpdateBranchButtonText();
            UpdateSourceButtonText();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_searchField == null)
                return;

            var left = Padding.Left;
            var right = ClientSize.Width - Padding.Right;
            var available = Math.Max(200, right - left);
            var row1Y = Padding.Top;
            var row2Y = row1Y + FieldHeight + RowGap;

            var gap = ColumnGap;
            var applyWidth = 118;
            var resetWidth = 108;
            var comboWidth = 138;

            var fixedWidth = applyWidth + resetWidth + comboWidth * 3 + gap * 5;
            if (available - fixedWidth < 180)
            {
                gap = 8;
                applyWidth = 104;
                resetWidth = 96;
                comboWidth = 122;
                fixedWidth = applyWidth + resetWidth + comboWidth * 3 + gap * 5;
            }

            var searchWidth = Math.Max(140, available - fixedWidth);

            var x = right;
            Place(_searchField, ref x, row1Y, searchWidth, FieldHeight, gap);
            Place(_deliveredField, ref x, row1Y, comboWidth, FieldHeight, gap);
            Place(_seenField, ref x, row1Y, comboWidth, FieldHeight, gap);
            Place(_presentationField, ref x, row1Y, comboWidth, FieldHeight, gap);
            Place(_applyButton, ref x, row1Y + 22, applyWidth, 40, gap);
            Place(_resetButton, ref x, row1Y + 22, resetWidth, 40, gap);

            var dateWidth = available >= 900 ? 184 : 164;
            var multiWidth = Math.Max(150, (available - dateWidth * 2 - gap * 3) / 2);

            x = right;
            Place(_fromField, ref x, row2Y, dateWidth, FieldHeight, gap);
            Place(_toField, ref x, row2Y, dateWidth, FieldHeight, gap);
            Place(_branchesField, ref x, row2Y, multiWidth, FieldHeight, gap);
            Place(_sourcesField, ref x, row2Y, multiWidth, FieldHeight, gap);
        }

        private static void Place(Control control, ref int right, int y, int width, int height, int gap)
        {
            control.SetBounds(right - width, y, width, height);
            right -= width + gap;
        }

        private static UiComboBox CreateTriStateCombo(string allLabel, string trueLabel, string falseLabel)
        {
            var combo = new UiComboBox();
            combo.Items.AddRange(new object[] { allLabel, trueLabel, falseLabel });
            combo.SelectedIndex = 0;
            return combo;
        }

        private static bool? ReadTriState(UiComboBox combo) => combo.SelectedIndex switch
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

        private static ContextMenuStrip CreateFilterMenu() => new ContextMenuStrip
        {
            RightToLeft = RightToLeft.Yes,
            Font = FaxTheme.Body,
            BackColor = FaxTheme.Surface,
            ForeColor = FaxTheme.Foreground,
            ShowImageMargin = false,
            ShowCheckMargin = true,
            Renderer = new UiMenuRenderer(),
            AutoClose = false
        };

        private void ShowMultiSelectMenu(
            ContextMenuStrip menu,
            IReadOnlyList<(int Id, string Name)> items,
            HashSet<int> selected,
            Control owner,
            Action refreshLabel)
        {
            menu.Items.Clear();

            foreach (var item in items)
            {
                var captured = item;
                var menuItem = new ToolStripMenuItem(captured.Name)
                {
                    Checked = selected.Contains(captured.Id),
                    CheckOnClick = false,
                    ForeColor = FaxTheme.Foreground,
                    BackColor = FaxTheme.Surface
                };
                menuItem.Click += (_, _) =>
                {
                    if (selected.Contains(captured.Id))
                        selected.Remove(captured.Id);
                    else
                        selected.Add(captured.Id);
                    menuItem.Checked = selected.Contains(captured.Id);
                    refreshLabel();
                };
                menu.Items.Add(menuItem);
            }

            if (items.Count == 0)
            {
                menu.Items.Add(new ToolStripMenuItem("لا توجد عناصر متاحة") { Enabled = false });
            }

            menu.Items.Add(new ToolStripSeparator());

            var clearItem = new ToolStripMenuItem("مسح التحديد")
            {
                ForeColor = FaxTheme.MutedForeground,
                BackColor = FaxTheme.Surface
            };
            clearItem.Click += (_, _) =>
            {
                selected.Clear();
                foreach (ToolStripMenuItem menuItem in menu.Items.OfType<ToolStripMenuItem>())
                    menuItem.Checked = false;
                refreshLabel();
            };
            menu.Items.Add(clearItem);

            var doneItem = new ToolStripMenuItem("تم")
            {
                Font = FaxTheme.BodyBold,
                ForeColor = FaxTheme.Primary,
                BackColor = FaxTheme.Surface
            };
            doneItem.Click += (_, _) => menu.Close();
            menu.Items.Add(doneItem);

            menu.Show(owner, new Point(0, owner.Height + 4));
        }

        private void ShowMultiSelectMenu(
            ContextMenuStrip menu,
            IReadOnlyList<Branch> items,
            HashSet<int> selected,
            Control owner,
            Action refreshLabel)
        {
            ShowMultiSelectMenu(
                menu,
                items.Select(b => (b.Id, b.Name)).ToList(),
                selected,
                owner,
                refreshLabel);
        }

        private void ShowMultiSelectMenu(
            ContextMenuStrip menu,
            IReadOnlyList<Source> items,
            HashSet<int> selected,
            Control owner,
            Action refreshLabel)
        {
            ShowMultiSelectMenu(
                menu,
                items.Select(s => (s.Id, s.Name)).ToList(),
                selected,
                owner,
                refreshLabel);
        }

        private void UpdateBranchButtonText()
        {
            _branchesButton.Text = _selectedBranches.Count == 0
                ? "الكل"
                : $"{_selectedBranches.Count} محدد";
        }

        private void UpdateSourceButtonText()
        {
            _sourcesButton.Text = _selectedSources.Count == 0
                ? "الكل"
                : $"{_selectedSources.Count} محدد";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _branchesMenu.Dispose();
                _sourcesMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

