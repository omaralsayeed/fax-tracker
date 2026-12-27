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
        private readonly FlowLayoutPanel _flow;
        private readonly UiInput _searchInput;
        private readonly UiCheckBox _useFromDate;
        private readonly UiDatePicker _fromDate;
        private readonly UiCheckBox _useToDate;
        private readonly UiDatePicker _toDate;
        private readonly UiComboBox _deliveredCombo;
        private readonly UiComboBox _seenCombo;
        private readonly UiComboBox _presentationCombo;
        private readonly CheckedListBox _branchesList;
        private readonly CheckedListBox _sourcesList;
        private readonly List<Branch> _branches = new List<Branch>();
        private readonly List<Source> _sources = new List<Source>();

        public FilterPanel()
        {
            Dock = DockStyle.Top;
            AutoSize = false;
            Padding = new Padding(FaxTheme.Space3);
            Margin = new Padding(0, 0, 0, FaxTheme.Space3);

            _flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = FaxTheme.Surface
            };

            _searchInput = new UiInput { Width = 240, AccessibleName = "بحث بالموضوع أو رقم القيد", Margin = new Padding(4) };
            _searchInput.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    Changed?.Invoke(this, BuildFilter());
                }
            };

            _useFromDate = new UiCheckBox { Text = "من:", Margin = new Padding(6, 10, 2, 4) };
            _fromDate = new UiDatePicker { Width = 130, Enabled = false, Margin = new Padding(2, 4, 6, 4) };
            _useFromDate.CheckedChanged += (_, _) => _fromDate.Enabled = _useFromDate.Checked;

            _useToDate = new UiCheckBox { Text = "إلى:", Margin = new Padding(6, 10, 2, 4) };
            _toDate = new UiDatePicker { Width = 130, Enabled = false, Margin = new Padding(2, 4, 6, 4) };
            _useToDate.CheckedChanged += (_, _) => _toDate.Enabled = _useToDate.Checked;

            _deliveredCombo = CreateTriStateCombo("التسليم: الكل", "تم التسليم", "لم يُسلَّم");
            _seenCombo = CreateTriStateCombo("المشاهدة: الكل", "تمت المشاهدة", "لم يُشاهد");
            _presentationCombo = CreateTriStateCombo("العرض: الكل", "له عرض شخصي", "بدون عرض");

            _branchesList = CreateCheckList(170);
            _sourcesList = CreateCheckList(170);

            var applyBtn = new UiButton
            {
                Text = "بحث وتصفية",
                Variant = UiButtonVariant.Primary,
                Width = 120,
                Margin = new Padding(6, 4, 4, 4)
            };
            applyBtn.Click += (_, _) => Changed?.Invoke(this, BuildFilter());

            var resetBtn = new UiButton
            {
                Text = "مسح الفلاتر",
                Variant = UiButtonVariant.Outline,
                Width = 110,
                Margin = new Padding(4)
            };
            resetBtn.Click += (_, _) =>
            {
                Reset();
                Changed?.Invoke(this, BuildFilter());
            };

            _flow.Controls.Add(WrapLabeled("بحث (الموضوع / رقم القيد)", _searchInput));
            _flow.Controls.Add(_useFromDate);
            _flow.Controls.Add(_fromDate);
            _flow.Controls.Add(_useToDate);
            _flow.Controls.Add(_toDate);
            _flow.Controls.Add(_deliveredCombo);
            _flow.Controls.Add(_seenCombo);
            _flow.Controls.Add(_presentationCombo);
            _flow.Controls.Add(WrapLabeled("الأفرع", _branchesList));
            _flow.Controls.Add(WrapLabeled("جهات الوارد", _sourcesList));
            _flow.Controls.Add(applyBtn);
            _flow.Controls.Add(resetBtn);

            Controls.Add(_flow);
            Resize += (_, _) => RecalculateHeight();
            _flow.Layout += (_, _) => RecalculateHeight();
            RecalculateHeight();
        }

        private void RecalculateHeight()
        {
            var availableWidth = Math.Max(320, ClientSize.Width - Padding.Horizontal);
            var pref = _flow.GetPreferredSize(new Size(availableWidth, 0));
            var targetHeight = pref.Height + Padding.Vertical + 6;
            if (Height != targetHeight)
                Height = targetHeight;
        }

        public event EventHandler<FaxFilter>? Changed;

        public void SetReferenceData(IReadOnlyList<Branch> branches, IReadOnlyList<Source> sources)
        {
            _branches.Clear();
            _branches.AddRange(branches);
            _branchesList.Items.Clear();
            foreach (var b in branches)
                _branchesList.Items.Add(b.Name, false);

            _sources.Clear();
            _sources.AddRange(sources);
            _sourcesList.Items.Clear();
            foreach (var s in sources)
                _sourcesList.Items.Add(s.Name, false);
        }

        public FaxFilter BuildFilter()
        {
            var selectedBranchIds = new List<int>();
            foreach (int index in _branchesList.CheckedIndices)
            {
                if (index >= 0 && index < _branches.Count)
                    selectedBranchIds.Add(_branches[index].Id);
            }

            var selectedSourceIds = new List<int>();
            foreach (int index in _sourcesList.CheckedIndices)
            {
                if (index >= 0 && index < _sources.Count)
                    selectedSourceIds.Add(_sources[index].Id);
            }

            return new FaxFilter(
                string.IsNullOrWhiteSpace(_searchInput.Text) ? null : _searchInput.Text.Trim(),
                _useFromDate.Checked ? _fromDate.Value.Date : null,
                _useToDate.Checked ? _toDate.Value.Date : null,
                selectedBranchIds.Count > 0 ? selectedBranchIds : null,
                selectedSourceIds.Count > 0 ? selectedSourceIds : null,
                ReadTriState(_deliveredCombo),
                ReadTriState(_seenCombo),
                ReadTriState(_presentationCombo));
        }

        public void Reset()
        {
            _searchInput.Text = string.Empty;
            _useFromDate.Checked = false;
            _useToDate.Checked = false;
            _deliveredCombo.SelectedIndex = 0;
            _seenCombo.SelectedIndex = 0;
            _presentationCombo.SelectedIndex = 0;
            for (var i = 0; i < _branchesList.Items.Count; i++)
                _branchesList.SetItemChecked(i, false);
            for (var i = 0; i < _sourcesList.Items.Count; i++)
                _sourcesList.SetItemChecked(i, false);
        }

        private static UiComboBox CreateTriStateCombo(string allLabel, string trueLabel, string falseLabel)
        {
            var combo = new UiComboBox { Width = 140, Margin = new Padding(4) };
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

        private static CheckedListBox CreateCheckList(int width) => new CheckedListBox
        {
            Width = width,
            Height = 68,
            CheckOnClick = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = FaxTheme.Surface,
            ForeColor = FaxTheme.Foreground,
            Font = FaxTheme.Caption,
            RightToLeft = RightToLeft.Yes
        };

        private static Panel WrapLabeled(string labelText, Control inner)
        {
            var panel = new Panel
            {
                AutoSize = true,
                Margin = new Padding(4),
                BackColor = Color.Transparent
            };
            var lbl = new Label
            {
                Dock = DockStyle.Top,
                Height = 18,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                Text = labelText
            };
            inner.Dock = DockStyle.Top;
            panel.Controls.Add(inner);
            panel.Controls.Add(lbl);
            return panel;
        }
    }
}
