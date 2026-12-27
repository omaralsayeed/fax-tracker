using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public sealed class UiNavItem
    {
        public UiNavItem(string key, string label, string iconGlyph)
        {
            Key = key;
            Label = label;
            IconGlyph = iconGlyph;
        }

        public string Key { get; }
        public string Label { get; }
        public string IconGlyph { get; }
    }

    public sealed class UiNavRail : Panel
    {
        private readonly FlowLayoutPanel _itemsPanel;
        private readonly List<(UiNavItem Item, UiButton Button)> _buttons = new List<(UiNavItem, UiButton)>();
        private string? _selectedKey;
        private bool _collapsed;

        public UiNavRail()
        {
            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.Surface;
            Dock = DockStyle.Left;
            Width = 220;
            Padding = new Padding(FaxTheme.Space2, FaxTheme.Space3, FaxTheme.Space2, FaxTheme.Space3);

            _itemsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Color.Transparent
            };

            Controls.Add(_itemsPanel);
        }

        public event EventHandler<string>? SelectedChanged;

        public bool Collapsed
        {
            get => _collapsed;
            set
            {
                if (_collapsed == value) return;
                _collapsed = value;
                Width = _collapsed ? 64 : 220;
                RefreshButtonTexts();
            }
        }

        public void SetItems(IEnumerable<UiNavItem> items, string? selectedKey = null)
        {
            _itemsPanel.Controls.Clear();
            _buttons.Clear();

            foreach (var item in items)
            {
                var btn = new UiButton
                {
                    Variant = UiButtonVariant.Ghost,
                    Width = _collapsed ? 48 : 200,
                    Height = 42,
                    Margin = new Padding(0, 0, 0, FaxTheme.Space1),
                    AccessibleName = item.Label,
                    Tag = item.Key
                };
                btn.Click += (_, _) => Select(item.Key);
                _buttons.Add((item, btn));
                _itemsPanel.Controls.Add(btn);
            }

            if (selectedKey != null)
                Select(selectedKey, raiseEvent: false);
            else if (_buttons.Count > 0)
                Select(_buttons[0].Item.Key, raiseEvent: false);

            RefreshButtonTexts();
        }

        public void Select(string key, bool raiseEvent = true)
        {
            _selectedKey = key;
            RefreshButtonTexts();
            if (raiseEvent)
                SelectedChanged?.Invoke(this, key);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(FaxTheme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, 0, Height);
        }

        private void RefreshButtonTexts()
        {
            foreach (var (item, btn) in _buttons)
            {
                var active = string.Equals(item.Key, _selectedKey, StringComparison.Ordinal);
                btn.Width = _collapsed ? 48 : 200;
                btn.Text = _collapsed ? item.IconGlyph : $"{item.IconGlyph}  {item.Label}";
                btn.Variant = active ? UiButtonVariant.Primary : UiButtonVariant.Ghost;
            }
        }
    }

    public sealed class UiTabs : FlowLayoutPanel
    {
        private readonly List<(string Key, UiButton Button)> _tabs = new List<(string, UiButton)>();
        private string? _selectedKey;

        public UiTabs()
        {
            RightToLeft = RightToLeft.Yes;
            BackColor = Color.Transparent;
            AutoSize = true;
            WrapContents = true;
            FlowDirection = FlowDirection.LeftToRight;
            Margin = new Padding(0);
        }

        public event EventHandler<string>? SelectedChanged;

        public void SetTabs(IEnumerable<(string Key, string Label)> tabs, string? selectedKey = null)
        {
            Controls.Clear();
            _tabs.Clear();

            foreach (var (key, label) in tabs)
            {
                var btn = new UiButton
                {
                    Text = label,
                    Height = FaxTheme.CompactControlHeight,
                    MinimumSize = new Size(90, FaxTheme.CompactControlHeight),
                    AutoSize = false,
                    Width = Math.Max(104, TextRenderer.MeasureText(label, FaxTheme.BodyBold).Width + 28),
                    Margin = new Padding(FaxTheme.Space1, 0, FaxTheme.Space1, FaxTheme.Space1)
                };
                btn.Click += (_, _) => Select(key);
                _tabs.Add((key, btn));
                Controls.Add(btn);
            }

            if (selectedKey != null)
                Select(selectedKey, raiseEvent: false);
            else if (_tabs.Count > 0)
                Select(_tabs[0].Key, raiseEvent: false);
        }

        public void Select(string key, bool raiseEvent = true)
        {
            _selectedKey = key;
            foreach (var (tabKey, btn) in _tabs)
                btn.Variant = string.Equals(tabKey, _selectedKey, StringComparison.Ordinal)
                    ? UiButtonVariant.Primary
                    : UiButtonVariant.Outline;

            if (raiseEvent)
                SelectedChanged?.Invoke(this, key);
        }
    }

    public sealed class UiPagination : Panel
    {
        private readonly UiButton _prevButton;
        private readonly UiButton _nextButton;
        private readonly Label _statusLabel;
        private int _page = 1;
        private int _totalPages = 1;

        public UiPagination()
        {
            RightToLeft = RightToLeft.Yes;
            BackColor = Color.Transparent;
            Height = FaxTheme.ControlHeight + 8;
            Dock = DockStyle.Bottom;

            _prevButton = new UiButton
            {
                Text = "السابق",
                Variant = UiButtonVariant.Outline,
                Width = 96,
                Height = FaxTheme.CompactControlHeight,
                Dock = DockStyle.Left
            };
            _prevButton.Click += (_, _) =>
            {
                if (_page > 1)
                    PageChanged?.Invoke(this, _page - 1);
            };

            _nextButton = new UiButton
            {
                Text = "التالي",
                Variant = UiButtonVariant.Outline,
                Width = 96,
                Height = FaxTheme.CompactControlHeight,
                Dock = DockStyle.Right
            };
            _nextButton.Click += (_, _) =>
            {
                if (_page < _totalPages)
                    PageChanged?.Invoke(this, _page + 1);
            };

            _statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                TextAlign = ContentAlignment.MiddleCenter
            };

            Controls.Add(_statusLabel);
            Controls.Add(_prevButton);
            Controls.Add(_nextButton);
            UpdateState(1, 0, 50);
        }

        public event EventHandler<int>? PageChanged;

        public void UpdateState(int page, int totalItems, int pageSize = 50)
        {
            _page = Math.Max(1, page);
            _totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)Math.Max(1, pageSize)));
            _prevButton.Enabled = _page > 1;
            _nextButton.Enabled = _page < _totalPages;
            _statusLabel.Text = $"صفحة {_page} من {_totalPages} — الإجمالي: {totalItems}";
        }
    }
}
