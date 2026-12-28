using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private const int ExpandedWidth = 228;
        private const int CollapsedWidth = 68;
        private const int ItemHeight = 44;
        private const int ItemGap = 6;
        private const int TopOffset = 54;

        private readonly List<UiNavItem> _items = new List<UiNavItem>();
        private readonly ToolTip _toolTip = new ToolTip();
        private string? _selectedKey;
        private bool _collapsed;
        private int _hoverIndex = -1;

        public UiNavRail()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.Surface;
            Dock = DockStyle.Left;
            Width = ExpandedWidth;
            TabStop = false;
        }

        public event EventHandler<string>? SelectedChanged;

        public bool Collapsed
        {
            get => _collapsed;
            set
            {
                if (_collapsed == value) return;
                _collapsed = value;
                Width = _collapsed ? CollapsedWidth : ExpandedWidth;
                _toolTip.Hide(this);
                Invalidate();
            }
        }

        public void SetItems(IEnumerable<UiNavItem> items, string? selectedKey = null)
        {
            _items.Clear();
            _items.AddRange(items);
            _hoverIndex = -1;

            if (selectedKey != null)
                _selectedKey = selectedKey;
            else if (_items.Count > 0)
                _selectedKey = _items[0].Key;

            Invalidate();
        }

        public void Select(string key, bool raiseEvent = true)
        {
            if (string.Equals(_selectedKey, key, StringComparison.Ordinal))
                return;

            _selectedKey = key;
            Invalidate();
            if (raiseEvent)
                SelectedChanged?.Invoke(this, key);
        }

        private Rectangle ItemBounds(int index)
        {
            var width = _collapsed ? 48 : Math.Max(1, Width - 24);
            var x = _collapsed ? (Width - width) / 2 : 12;
            var y = TopOffset + index * (ItemHeight + ItemGap);
            return new Rectangle(x, y, width, ItemHeight);
        }

        private int HitTest(Point point)
        {
            for (var i = 0; i < _items.Count; i++)
            {
                if (ItemBounds(i).Contains(point))
                    return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var hit = HitTest(e.Location);
            if (hit != _hoverIndex)
            {
                _hoverIndex = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }

            if (_collapsed && hit >= 0)
            {
                _toolTip.Show(_items[hit].Label, this, e.X + 12, e.Y + 18, 1800);
            }
            else if (_collapsed)
            {
                _toolTip.Hide(this);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
            _toolTip.Hide(this);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left)
                return;

            var hit = HitTest(e.Location);
            if (hit >= 0)
                Select(_items[hit].Key);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(BackColor);

            using (var pen = new Pen(FaxTheme.Border, 1f))
                g.DrawLine(pen, 0, 0, 0, Height);

            if (!_collapsed)
            {
                var titleRect = new Rectangle(16, 16, Math.Max(1, Width - 32), 24);
                TextRenderer.DrawText(
                    g,
                    "القائمة الرئيسية",
                    FaxTheme.CaptionBold,
                    titleRect,
                    FaxTheme.MutedForeground,
                    TextFormatFlags.Right |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.RightToLeft |
                    TextFormatFlags.NoPrefix);
            }

            for (var i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                var bounds = ItemBounds(i);
                var active = string.Equals(item.Key, _selectedKey, StringComparison.Ordinal);
                var hovered = i == _hoverIndex;

                if (active)
                {
                    using var shadowPath = FaxTheme.CreateRoundedRect(
                        new Rectangle(bounds.X, bounds.Y + 2, bounds.Width, bounds.Height),
                        FaxTheme.RadiusControl);
                    using var shadow = new SolidBrush(Color.FromArgb(28, FaxTheme.Primary));
                    g.FillPath(shadow, shadowPath);

                    using var path = FaxTheme.CreateRoundedRect(bounds, FaxTheme.RadiusControl);
                    using var brush = new SolidBrush(FaxTheme.Primary);
                    g.FillPath(brush, path);
                }
                else if (hovered)
                {
                    using var path = FaxTheme.CreateRoundedRect(bounds, FaxTheme.RadiusControl);
                    using var brush = new SolidBrush(FaxTheme.SurfaceMuted);
                    g.FillPath(brush, path);
                }

                var iconColor = active
                    ? Color.White
                    : hovered ? FaxTheme.Primary : FaxTheme.MutedForeground;
                var textColor = active
                    ? Color.White
                    : hovered ? FaxTheme.Foreground : FaxTheme.Foreground;

                if (_collapsed)
                {
                    var iconRect = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                    TextRenderer.DrawText(
                        g,
                        item.IconGlyph,
                        FaxTheme.IconFont,
                        iconRect,
                        iconColor,
                        TextFormatFlags.HorizontalCenter |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPrefix);
                }
                else
                {
                    var iconRect = new Rectangle(bounds.Right - 38, bounds.Y, 26, bounds.Height);
                    TextRenderer.DrawText(
                        g,
                        item.IconGlyph,
                        FaxTheme.IconFont,
                        iconRect,
                        iconColor,
                        TextFormatFlags.HorizontalCenter |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPrefix);

                    var textRect = new Rectangle(bounds.Left + 14, bounds.Y, Math.Max(1, bounds.Width - 54), bounds.Height);
                    TextRenderer.DrawText(
                        g,
                        item.Label,
                        FaxTheme.BodyBold,
                        textRect,
                        textColor,
                        TextFormatFlags.Right |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.RightToLeft |
                        TextFormatFlags.EndEllipsis |
                        TextFormatFlags.NoPrefix);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _toolTip.Dispose();
            base.Dispose(disposing);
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
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = true;
            FlowDirection = FlowDirection.RightToLeft;
            Margin = new Padding(0);
        }

        public event EventHandler<string>? SelectedChanged;

        public void SetTabs(IEnumerable<(string Key, string Label)> tabs, string? selectedKey = null)
        {
            Controls.Clear();
            _tabs.Clear();

            foreach (var (key, label) in tabs)
            {
                var width = Math.Max(104, TextRenderer.MeasureText(label, FaxTheme.BodyBold).Width + 30);
                var btn = new UiButton
                {
                    Text = label,
                    Height = FaxTheme.CompactControlHeight,
                    MinimumSize = new Size(90, FaxTheme.CompactControlHeight),
                    AutoSize = false,
                    Width = width,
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
            var changed = !string.Equals(_selectedKey, key, StringComparison.Ordinal);
            _selectedKey = key;
            foreach (var (tabKey, btn) in _tabs)
                btn.Variant = string.Equals(tabKey, _selectedKey, StringComparison.Ordinal)
                    ? UiButtonVariant.Primary
                    : UiButtonVariant.Outline;

            if (raiseEvent && changed)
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
            Height = FaxTheme.ControlHeight + 14;
            Dock = DockStyle.Bottom;

            _prevButton = new UiButton
            {
                Text = "السابق",
                Variant = UiButtonVariant.Outline,
                Width = 96,
                Height = FaxTheme.CompactControlHeight,
                Dock = DockStyle.Right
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
                Dock = DockStyle.Left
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
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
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
            _statusLabel.Text = $"صفحة {_page} من {_totalPages}  •  الإجمالي: {totalItems}";
        }
    }

    /// <summary>Themed renderer/colour table for context menus and tray menus.</summary>
    public sealed class UiMenuRenderer : ToolStripProfessionalRenderer
    {
        public UiMenuRenderer() : base(new UiMenuColorTable())
        {
            RoundedEdges = false;
        }
    }

    public sealed class UiMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => FaxTheme.Surface;
        public override Color MenuBorder => FaxTheme.Border;
        public override Color MenuItemBorder => FaxTheme.Border;
        public override Color MenuItemSelected => FaxTheme.PrimarySoft;
        public override Color MenuItemSelectedGradientBegin => FaxTheme.PrimarySoft;
        public override Color MenuItemSelectedGradientEnd => FaxTheme.PrimarySoft;
        public override Color MenuItemPressedGradientBegin => FaxTheme.PrimarySoft;
        public override Color MenuItemPressedGradientEnd => FaxTheme.PrimarySoft;
        public override Color ImageMarginGradientBegin => FaxTheme.Surface;
        public override Color ImageMarginGradientMiddle => FaxTheme.Surface;
        public override Color ImageMarginGradientEnd => FaxTheme.Surface;
        public override Color SeparatorDark => FaxTheme.Border;
        public override Color SeparatorLight => FaxTheme.Border;
    }
}
