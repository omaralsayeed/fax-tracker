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
        private const int BaseExpandedWidth = 268;
        private const int BaseCollapsedWidth = 72;
        private const int HeaderHeight = 52;
        private const int ItemHeight = 48;
        private const int ItemGap = 8;
        private const int TopOffset = HeaderHeight + 12;

        private readonly List<UiNavItem> _items = new List<UiNavItem>();
        private readonly ToolTip _toolTip = new ToolTip();
        private string? _selectedKey;
        private bool _collapsed;
        private int _hoverIndex = -1;
        private bool _hoverToggle;

        public UiNavRail()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.Sidebar;
            Dock = DockStyle.Left;
            Width = ComputeExpandedWidth();
            TabStop = false;
        }

        private float DpiScale => DeviceDpi > 0 ? Math.Max(1f, DeviceDpi / 96f) : 1f;

        private int ComputeCollapsedWidth() => (int)Math.Round(BaseCollapsedWidth * DpiScale);

        private int ComputeExpandedWidth()
        {
            var scale = DpiScale;
            var chipSize = (int)Math.Round(34 * scale);
            var chrome = chipSize + (int)Math.Round(76 * scale); // outer margins + icon chip + right/left text padding

            var maxLabelWidth = TextRenderer.MeasureText(
                "القائمة الرئيسية",
                FaxTheme.BodyBold,
                Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix).Width + (int)Math.Round(66 * scale);

            foreach (var item in _items)
            {
                var w = TextRenderer.MeasureText(
                    item.Label,
                    FaxTheme.NavFontActive,
                    Size.Empty,
                    TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix).Width + chrome;
                if (w > maxLabelWidth)
                    maxLabelWidth = w;
            }

            var minWidth = (int)Math.Round(BaseExpandedWidth * scale);
            return Math.Max(minWidth, maxLabelWidth);
        }

        private void ApplyRailWidth()
        {
            var target = _collapsed ? ComputeCollapsedWidth() : ComputeExpandedWidth();
            if (Width != target)
                Width = target;
        }

        protected override void OnCreateControl()
        {
            base.OnCreateControl();
            ApplyRailWidth();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            ApplyRailWidth();
        }

        public event EventHandler<string>? SelectedChanged;
        public event EventHandler<bool>? CollapsedChanged;

        public bool Collapsed
        {
            get => _collapsed;
            set
            {
                if (_collapsed == value) return;
                _collapsed = value;
                ApplyRailWidth();
                _hoverToggle = false;
                _hoverIndex = -1;
                _toolTip.Hide(this);
                Invalidate();
                CollapsedChanged?.Invoke(this, _collapsed);
            }
        }

        public void ToggleCollapsed() => Collapsed = !Collapsed;

        public void SetItems(IEnumerable<UiNavItem> items, string? selectedKey = null)
        {
            _items.Clear();
            _items.AddRange(items);
            _hoverIndex = -1;

            if (selectedKey != null)
                _selectedKey = selectedKey;
            else if (_items.Count > 0)
                _selectedKey = _items[0].Key;

            ApplyRailWidth();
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

        private Rectangle ToggleBounds()
        {
            const int size = 34;
            if (_collapsed)
                return new Rectangle((Width - size) / 2, (HeaderHeight - size) / 2, size, size);

            return new Rectangle(12, (HeaderHeight - size) / 2, size, size);
        }

        private Rectangle ItemBounds(int index)
        {
            var width = _collapsed ? 50 : Math.Max(1, Width - 20);
            var x = _collapsed ? (Width - width) / 2 : 10;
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
            var overToggle = ToggleBounds().Contains(e.Location);
            var hit = overToggle ? -1 : HitTest(e.Location);

            if (overToggle != _hoverToggle || hit != _hoverIndex)
            {
                _hoverToggle = overToggle;
                _hoverIndex = hit;
                Cursor = overToggle || hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }

            if (overToggle)
            {
                _toolTip.Show(_collapsed ? "توسيع القائمة" : "طي القائمة", this, e.X + 12, e.Y + 18, 1600);
            }
            else if (_collapsed && hit >= 0)
            {
                _toolTip.Show(_items[hit].Label, this, e.X + 12, e.Y + 18, 1800);
            }
            else
            {
                _toolTip.Hide(this);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1 || _hoverToggle)
            {
                _hoverIndex = -1;
                _hoverToggle = false;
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

            if (ToggleBounds().Contains(e.Location))
            {
                ToggleCollapsed();
                return;
            }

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

            using (var pen = new Pen(Color.FromArgb(45, 248, 244, 237), 1f))
            {
                g.DrawLine(pen, 0, 0, 0, Height);
                g.DrawLine(pen, 10, HeaderHeight, Math.Max(10, Width - 10), HeaderHeight);
            }

            // Header toggle button
            var toggleRect = ToggleBounds();
            using (var togglePath = FaxTheme.CreateRoundedRect(toggleRect, 8))
            {
                var toggleBack = _hoverToggle ? FaxTheme.SidebarHover : Color.FromArgb(30, 248, 244, 237);
                using var toggleBrush = new SolidBrush(toggleBack);
                g.FillPath(toggleBrush, togglePath);
                if (_hoverToggle)
                {
                    using var toggleBorder = new Pen(FaxTheme.SidebarMuted, 1f);
                    g.DrawPath(toggleBorder, togglePath);
                }
            }
            UiIcons.DrawGlyph(
                g,
                _collapsed ? UiIcons.Bars : UiIcons.AnglesRight,
                11f,
                toggleRect,
                FaxTheme.SidebarText);

            if (!_collapsed)
            {
                var titleRect = new Rectangle(toggleRect.Right + 8, 0, Math.Max(1, Width - toggleRect.Right - 22), HeaderHeight);
                TextRenderer.DrawText(
                    g,
                    "القائمة الرئيسية",
                    FaxTheme.BodyBold,
                    titleRect,
                    FaxTheme.SidebarMuted,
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
                        FaxTheme.RadiusControl + 2);
                    using var shadow = new SolidBrush(Color.FromArgb(38, 0, 0, 0));
                    g.FillPath(shadow, shadowPath);

                    using var path = FaxTheme.CreateRoundedRect(bounds, FaxTheme.RadiusControl + 2);
                    using var brush = new SolidBrush(FaxTheme.SidebarActive);
                    g.FillPath(brush, path);

                    // Dark Brown accent bar on the active edge
                    var barRect = new Rectangle(bounds.Right - 4, bounds.Y + 10, 3, Math.Max(1, bounds.Height - 20));
                    using var barPath = FaxTheme.CreateRoundedRect(barRect, 2);
                    using var barBrush = new SolidBrush(FaxTheme.Primary);
                    g.FillPath(barBrush, barPath);
                }
                else if (hovered)
                {
                    using var path = FaxTheme.CreateRoundedRect(bounds, FaxTheme.RadiusControl + 2);
                    using var brush = new SolidBrush(FaxTheme.SidebarHover);
                    g.FillPath(brush, path);
                }

                var chipBack = active
                    ? Color.FromArgb(26, 75, 46, 31)
                    : hovered ? Color.FromArgb(38, 248, 244, 237) : Color.FromArgb(24, 248, 244, 237);
                var iconColor = active
                    ? FaxTheme.Primary
                    : FaxTheme.SidebarText;
                var textColor = active
                    ? FaxTheme.Primary
                    : FaxTheme.SidebarText;

                var chipSize = (int)Math.Round(34 * DpiScale);
                if (_collapsed)
                {
                    var chipRect = new Rectangle(
                        bounds.X + (bounds.Width - chipSize) / 2,
                        bounds.Y + (bounds.Height - chipSize) / 2,
                        chipSize,
                        chipSize);
                    using (var chipPath = FaxTheme.CreateRoundedRect(chipRect, 9))
                    using (var chipBrush = new SolidBrush(chipBack))
                        g.FillPath(chipBrush, chipPath);

                    UiIcons.DrawGlyph(g, item.IconGlyph, 13f, chipRect, iconColor);
                }
                else
                {
                    var chipRect = new Rectangle(
                        bounds.Right - chipSize - 11,
                        bounds.Y + (bounds.Height - chipSize) / 2,
                        chipSize,
                        chipSize);
                    using (var chipPath = FaxTheme.CreateRoundedRect(chipRect, 9))
                    using (var chipBrush = new SolidBrush(chipBack))
                        g.FillPath(chipBrush, chipPath);

                    UiIcons.DrawGlyph(g, item.IconGlyph, 13f, chipRect, iconColor);

                    var textRect = new Rectangle(
                        bounds.Left + 12,
                        bounds.Y,
                        Math.Max(1, chipRect.Left - bounds.Left - 20),
                        bounds.Height);
                    TextRenderer.DrawText(
                        g,
                        item.Label,
                        active ? FaxTheme.NavFontActive : FaxTheme.NavFont,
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
                var hasIcon = !string.IsNullOrEmpty(UiIconCatalog.ForAction(label));
                var width = Math.Max(110, TextRenderer.MeasureText(label, FaxTheme.ButtonFont).Width + (hasIcon ? 58 : 34));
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
