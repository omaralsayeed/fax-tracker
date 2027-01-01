using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public sealed class UiInput : Panel
    {
        private readonly TextBox _textBox;
        private readonly Label _errorLabel;
        private bool _focused;
        private bool _hasError;

        public UiInput()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);

            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.InputBack;
            Size = new Size(260, FaxTheme.ControlHeight);
            MinimumSize = new Size(120, FaxTheme.ControlHeight);
            Padding = new Padding(10, 8, 10, 6);

            _textBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Top,
                Font = FaxTheme.InputFont,
                BackColor = FaxTheme.InputBack,
                ForeColor = FaxTheme.Foreground,
                RightToLeft = RightToLeft.Yes
            };
            _textBox.GotFocus += (_, _) => { _focused = true; Invalidate(); };
            _textBox.LostFocus += (_, _) => { _focused = false; Invalidate(); };
            _textBox.TextChanged += (_, e) => TextChanged?.Invoke(this, e);
            _textBox.KeyDown += (_, e) => KeyDown?.Invoke(this, e);

            _errorLabel = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 18,
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.Danger,
                BackColor = Color.Transparent,
                Visible = false
            };

            Controls.Add(_textBox);
            Controls.Add(_errorLabel);
        }

        public new event EventHandler? TextChanged;
        public new event KeyEventHandler? KeyDown;

        public override string Text
        {
            get => _textBox.Text;
            set => _textBox.Text = value ?? string.Empty;
        }

        public bool Multiline
        {
            get => _textBox.Multiline;
            set
            {
                _textBox.Multiline = value;
                _textBox.ScrollBars = value ? ScrollBars.Vertical : ScrollBars.None;
                if (value)
                {
                    _textBox.Dock = DockStyle.Fill;
                    if (Height < 88) Height = 88;
                }
                else
                {
                    _textBox.Dock = DockStyle.Top;
                    Height = _hasError ? 60 : FaxTheme.ControlHeight;
                }
            }
        }

        public bool UseSystemPasswordChar
        {
            get => _textBox.UseSystemPasswordChar;
            set => _textBox.UseSystemPasswordChar = value;
        }

        public bool ReadOnly
        {
            get => _textBox.ReadOnly;
            set
            {
                _textBox.ReadOnly = value;
                _textBox.BackColor = value ? FaxTheme.SurfaceMuted : FaxTheme.InputBack;
                Invalidate();
            }
        }

        public int MaxLength
        {
            get => _textBox.MaxLength;
            set => _textBox.MaxLength = value;
        }

        public void SetError(string? message)
        {
            _hasError = !string.IsNullOrWhiteSpace(message);
            _errorLabel.Text = message ?? string.Empty;
            _errorLabel.Visible = _hasError;
            if (!Multiline)
                Height = _hasError ? FaxTheme.ControlHeight + 20 : FaxTheme.ControlHeight;
            Invalidate();
        }

        public void FocusInput() => _textBox.Focus();

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (BackColor == Color.Transparent)
                base.OnPaintBackground(e);
            else
                g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var boxHeight = _hasError ? Math.Max(FaxTheme.ControlHeight, Height - 20) : Height - 2;
            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, boxHeight - 2));
            var back = _textBox.ReadOnly || !Enabled ? FaxTheme.SurfaceMuted : FaxTheme.InputBack;
            var border = _hasError
                ? FaxTheme.Danger
                : _focused ? FaxTheme.Primary : FaxTheme.InputBorder;

            using var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusControl);
            using (var brush = new SolidBrush(back))
                g.FillPath(brush, path);
            using var pen = new Pen(border, _focused || _hasError ? 1.5f : 1f);
            g.DrawPath(pen, path);
        }
    }

    public sealed class UiComboBox : ComboBox
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_ERASEBKGND = 0x0014;
        private bool _hovered;
        private bool _droppedDown;

        public UiComboBox()
        {
            RightToLeft = RightToLeft.Yes;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            Font = FaxTheme.DropdownFont;
            BackColor = FaxTheme.InputBack;
            ForeColor = FaxTheme.Foreground;
            ItemHeight = 34;
            Height = FaxTheme.ControlHeight;
            IntegralHeight = false;
            DropDownHeight = 280;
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

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnDropDown(EventArgs e)
        {
            base.OnDropDown(e);
            _droppedDown = true;
            Invalidate();
        }

        protected override void OnDropDownClosed(EventArgs e)
        {
            base.OnDropDownClosed(e);
            _droppedDown = false;
            Invalidate();
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count)
                return;

            // Closed edit face is painted cleanly by WndProc WM_PAINT.
            if ((e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit)
                return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var isHighlighted = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            var isCurrent = e.Index == SelectedIndex;

            using (var bg = new SolidBrush(FaxTheme.InputBack))
                g.FillRectangle(bg, e.Bounds);

            if (isHighlighted || isCurrent)
            {
                var pill = Rectangle.Inflate(e.Bounds, -4, -2);
                using var path = FaxTheme.CreateRoundedRect(pill, 6);
                using var fill = new SolidBrush(isHighlighted ? FaxTheme.PrimarySoft : FaxTheme.RowAlt);
                g.FillPath(fill, path);
            }

            var isRtl = RightToLeft == RightToLeft.Yes;
            var text = GetItemText(Items[e.Index]);
            var textBounds = isRtl
                ? new Rectangle(e.Bounds.X + 10, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 36), e.Bounds.Height)
                : new Rectangle(e.Bounds.X + 28, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 36), e.Bounds.Height);

            if (isCurrent)
            {
                var checkRect = isRtl
                    ? new Rectangle(e.Bounds.Right - 26, e.Bounds.Y, 18, e.Bounds.Height)
                    : new Rectangle(e.Bounds.X + 8, e.Bounds.Y, 18, e.Bounds.Height);
                UiIcons.DrawGlyph(g, UiIcons.Check, 9.5f, checkRect, FaxTheme.Primary);
            }

            var font = isCurrent || isHighlighted ? FaxTheme.TableBold : FaxTheme.DropdownFont;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            flags |= isRtl
                ? TextFormatFlags.Right | TextFormatFlags.RightToLeft
                : TextFormatFlags.Left;

            TextRenderer.DrawText(
                g,
                text,
                font,
                textBounds,
                isHighlighted || isCurrent ? FaxTheme.Primary : FaxTheme.Foreground,
                flags);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ERASEBKGND)
            {
                m.Result = (IntPtr)1;
                return;
            }

            base.WndProc(ref m);

            if (m.Msg == WM_PAINT)
                PaintCustomComboFace();
        }

        private void PaintCustomComboFace()
        {
            if (Width <= 0 || Height <= 0 || IsDisposed)
                return;

            using var g = Graphics.FromHwnd(Handle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            var back = Enabled ? FaxTheme.InputBack : FaxTheme.SurfaceMuted;
            var active = _droppedDown || Focused;
            var border = active
                ? FaxTheme.Primary
                : _hovered && Enabled ? FaxTheme.PrimaryHover : FaxTheme.InputBorder;

            using (var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusControl))
            {
                using (var bg = new SolidBrush(back))
                    g.FillPath(bg, path);
                using var pen = new Pen(border, active ? 1.5f : 1f);
                g.DrawPath(pen, path);
            }

            var isRtl = RightToLeft == RightToLeft.Yes;
            var chevronRect = isRtl
                ? new Rectangle(rect.Left + 8, rect.Top, 22, rect.Height)
                : new Rectangle(rect.Right - 30, rect.Top, 22, rect.Height);
            var chevronColor = Enabled
                ? (active ? FaxTheme.Primary : FaxTheme.MutedForeground)
                : FaxTheme.BorderStrong;
            UiIcons.DrawGlyph(g, UiIcons.ChevronDown, 9.5f, chevronRect, chevronColor);

            var text = SelectedIndex >= 0 && SelectedIndex < Items.Count
                ? GetItemText(Items[SelectedIndex])
                : Text;
            var textRect = isRtl
                ? new Rectangle(rect.Left + 30, rect.Top, Math.Max(1, rect.Width - 42), rect.Height)
                : new Rectangle(rect.Left + 12, rect.Top, Math.Max(1, rect.Width - 42), rect.Height);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            flags |= isRtl
                ? TextFormatFlags.Right | TextFormatFlags.RightToLeft
                : TextFormatFlags.Left;

            TextRenderer.DrawText(
                g,
                text,
                Font,
                textRect,
                Enabled ? FaxTheme.Foreground : FaxTheme.MutedForeground,
                flags);
        }
    }

    /// <summary>
    /// Themed owner-drawn list box with comfortable row height and RTL-aware text.
    /// </summary>
    public sealed class UiListBox : ListBox
    {
        public UiListBox()
        {
            RightToLeft = RightToLeft.Yes;
            BorderStyle = BorderStyle.None;
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 34;
            IntegralHeight = false;
            Font = FaxTheme.Body;
            BackColor = FaxTheme.Surface;
            ForeColor = FaxTheme.Foreground;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count)
                return;

            var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (var back = new SolidBrush(selected ? FaxTheme.PrimarySoft : FaxTheme.InputBack))
                e.Graphics.FillRectangle(back, e.Bounds);

            var text = GetItemText(Items[e.Index]);
            var textBounds = new Rectangle(
                e.Bounds.X + 12,
                e.Bounds.Y,
                Math.Max(1, e.Bounds.Width - 24),
                e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                text,
                Font,
                textBounds,
                selected ? FaxTheme.Primary : FaxTheme.Foreground,
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.Right |
                TextFormatFlags.RightToLeft |
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>
    /// Standard labeled form field: caption above the input, consistent vertical rhythm,
    /// and automatic height tracking when inputs grow (e.g. validation messages).
    /// </summary>
    public sealed class UiField : Panel
    {
        private const int LabelHeight = 22;
        private readonly Label _label;
        private readonly Control _control;
        private int _rowHeight = FaxTheme.ControlHeight;

        public UiField(string label, Control control)
        {
            if (control == null)
                throw new ArgumentNullException(nameof(control));

            RightToLeft = RightToLeft.Yes;
            BackColor = Color.Transparent;
            Margin = new Padding(0, 0, 0, 10);

            _control = control;
            _control.Dock = DockStyle.None;
            _control.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            _label = new Label
            {
                Dock = DockStyle.None,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = label ?? string.Empty,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            Controls.Add(_control);
            Controls.Add(_label);
            _control.SizeChanged += (_, _) => SyncMetrics();

            SyncMetrics();
        }

        public string Label
        {
            get => _label.Text;
            set => _label.Text = value ?? string.Empty;
        }

        public Control FieldControl => _control;

        public override string Text
        {
            get => _control.Text;
            set => _control.Text = value;
        }

        public int RowHeight
        {
            get => _rowHeight;
            set
            {
                if (value < 1) return;
                _rowHeight = value;
                Height = LabelHeight + _rowHeight;
                PerformLayout();
            }
        }

        private void SyncMetrics()
        {
            _rowHeight = Math.Max(FaxTheme.ControlHeight, _control.Height);
            Height = LabelHeight + _rowHeight;
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);

            if (_label == null || _control == null)
                return;

            var width = Math.Max(1, ClientSize.Width);
            _label.SetBounds(2, 0, Math.Max(1, width - 4), LabelHeight);

            var controlHeight = _control.Height;
            var y = LabelHeight + Math.Max(0, (_rowHeight - controlHeight) / 2);
            _control.SetBounds(0, y, width, controlHeight);
        }
    }

    /// <summary>
    /// Modern Earthy themed date picker field that opens <see cref="UiCalendarPopup"/>.
    /// Keeps API compatibility with <see cref="DateTimePicker"/> for existing forms.
    /// </summary>
    public sealed class UiDatePicker : Control
    {
        private DateTime _value = DateTime.Today;
        private bool _checked = true;
        private bool _showCheckBox;
        private bool _hovered;
        private bool _popupOpen;
        private UiCalendarPopup? _activePopup;

        public UiDatePicker()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            Font = FaxTheme.InputFont;
            Height = FaxTheme.ControlHeight;
            MinimumSize = new Size(110, FaxTheme.ControlHeight);
            Size = new Size(180, FaxTheme.ControlHeight);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public event EventHandler? ValueChanged;

        public DateTime Value
        {
            get => _value;
            set
            {
                var next = value.Date;
                if (_value == next)
                    return;
                _value = next;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool ShowCheckBox
        {
            get => _showCheckBox;
            set
            {
                if (_showCheckBox == value)
                    return;
                _showCheckBox = value;
                Invalidate();
            }
        }

        public bool Checked
        {
            get => !_showCheckBox || _checked;
            set
            {
                if (_checked == value)
                    return;
                _checked = value;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public DateTimePickerFormat Format { get; set; } = DateTimePickerFormat.Short;

        public string CustomFormat { get; set; } = "yyyy-MM-dd";

        private Rectangle CheckBoxRect()
        {
            const int box = 18;
            var y = (Height - box) / 2;
            return RightToLeft == RightToLeft.Yes
                ? new Rectangle(Width - 10 - box, y, box, box)
                : new Rectangle(10, y, box, box);
        }

        private Rectangle IconRect()
        {
            const int w = 22;
            return RightToLeft == RightToLeft.Yes
                ? new Rectangle(8, 1, w, Math.Max(1, Height - 3))
                : new Rectangle(Width - 8 - w, 1, w, Math.Max(1, Height - 3));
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

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!Enabled || e.Button != MouseButtons.Left)
                return;

            Focus();

            if (_showCheckBox)
            {
                var hit = Rectangle.Inflate(CheckBoxRect(), 5, 6);
                if (hit.Contains(e.Location))
                {
                    Checked = !_checked;
                    return;
                }
            }

            ToggleCalendarPopup();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled)
                return;

            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                ToggleCalendarPopup();
            }
            else if ((e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back) && _showCheckBox && _checked)
            {
                e.Handled = true;
                Checked = false;
            }
        }

        private void ToggleCalendarPopup()
        {
            if (_popupOpen && _activePopup != null)
            {
                _activePopup.Close();
                return;
            }

            var initial = _value.Year >= 1900 ? _value : DateTime.Today;
            var popup = new UiCalendarPopup(
                initial,
                showClear: _showCheckBox,
                onDateSelected: date =>
                {
                    var changed = _value != date.Date || (_showCheckBox && !_checked);
                    _value = date.Date;
                    if (_showCheckBox)
                        _checked = true;
                    Invalidate();
                    if (changed)
                        ValueChanged?.Invoke(this, EventArgs.Empty);
                },
                onClear: () =>
                {
                    if (_showCheckBox && _checked)
                    {
                        _checked = false;
                        Invalidate();
                        ValueChanged?.Invoke(this, EventArgs.Empty);
                    }
                });

            popup.Closed += (_, _) =>
            {
                _popupOpen = false;
                if (ReferenceEquals(_activePopup, popup))
                    _activePopup = null;
                if (!IsDisposed)
                    Invalidate();

                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke((Action)(() => { if (!popup.IsDisposed) popup.Dispose(); }));
            };

            _activePopup = popup;
            _popupOpen = true;
            Invalidate();

            var popupWidth = popup.GetPreferredSize(Size.Empty).Width;
            var screen = Screen.FromControl(this).WorkingArea;
            var origin = PointToScreen(new Point(RightToLeft == RightToLeft.Yes ? Width - popupWidth : 0, Height + 4));
            if (origin.X < screen.Left + 8)
                origin.X = screen.Left + 8;
            if (origin.X + popupWidth > screen.Right - 8)
                origin.X = Math.Max(screen.Left + 8, screen.Right - popupWidth - 8);
            var popupHeight = popup.GetPreferredSize(Size.Empty).Height;
            if (origin.Y + popupHeight > screen.Bottom - 8)
            {
                var above = PointToScreen(new Point(0, -popupHeight - 4)).Y;
                origin.Y = Math.Max(screen.Top + 8, above);
            }

            popup.Show(origin);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            var active = _popupOpen || Focused;
            var back = Enabled ? FaxTheme.InputBack : FaxTheme.SurfaceMuted;
            var border = active
                ? FaxTheme.Primary
                : _hovered && Enabled ? FaxTheme.PrimaryHover : FaxTheme.InputBorder;

            using (var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusControl))
            {
                using (var bg = new SolidBrush(back))
                    g.FillPath(bg, path);
                using var pen = new Pen(border, active ? 1.5f : 1f);
                g.DrawPath(pen, path);
            }

            var isRtl = RightToLeft == RightToLeft.Yes;
            var isChecked = !_showCheckBox || _checked;

            // Optional checkbox (RTL right edge)
            var textRightPad = 10;
            if (_showCheckBox)
            {
                var cb = CheckBoxRect();
                using var cbPath = FaxTheme.CreateRoundedRect(cb, 5);
                if (isChecked && Enabled)
                {
                    using var fill = new SolidBrush(FaxTheme.Primary);
                    g.FillPath(fill, cbPath);
                    UiIcons.DrawGlyph(g, UiIcons.Check, 8.5f, cb, FaxTheme.SidebarText);
                }
                else
                {
                    using var fill = new SolidBrush(Enabled ? FaxTheme.InputBack : FaxTheme.SurfaceMuted);
                    g.FillPath(fill, cbPath);
                    using var pen = new Pen(isChecked ? FaxTheme.BorderStrong : FaxTheme.InputBorder, 1.25f);
                    g.DrawPath(pen, cbPath);
                    if (isChecked)
                        UiIcons.DrawGlyph(g, UiIcons.Check, 8.5f, cb, FaxTheme.MutedForeground);
                }
                textRightPad = cb.Width + 16;
            }

            // Calendar icon (RTL left edge)
            var iconRect = IconRect();
            var iconColor = !Enabled
                ? FaxTheme.BorderStrong
                : isChecked ? FaxTheme.Primary : FaxTheme.MutedForeground;
            UiIcons.DrawGlyph(g, UiIcons.CalendarDays, 10.5f, iconRect, iconColor);

            // Date value or muted placeholder when unchecked
            var fmt = Format == DateTimePickerFormat.Custom && !string.IsNullOrWhiteSpace(CustomFormat)
                ? CustomFormat
                : "yyyy-MM-dd";
            var display = isChecked
                ? "\u200E" + _value.ToString(fmt, CultureInfo.InvariantCulture)
                : "غير محدد";
            var textRect = isRtl
                ? new Rectangle(iconRect.Right + 4, rect.Top, Math.Max(1, rect.Right - textRightPad - iconRect.Right - 4), rect.Height)
                : new Rectangle(textRightPad, rect.Top, Math.Max(1, iconRect.Left - textRightPad - 4), rect.Height);
            var textColor = !Enabled
                ? FaxTheme.MutedForeground
                : isChecked ? FaxTheme.Foreground : FaxTheme.MutedForeground;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            flags |= isRtl
                ? TextFormatFlags.Right | TextFormatFlags.RightToLeft
                : TextFormatFlags.Left;

            TextRenderer.DrawText(g, display, Font, textRect, textColor, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _activePopup != null)
            {
                _activePopup.Dispose();
                _activePopup = null;
            }
            base.Dispose(disposing);
        }
    }
    /// <summary>
    /// Date+time picker that uses the themed UiCalendarPopup for the date
    /// and a compact time input (HH:mm) for the time. Keeps DateTimePicker-compatible API.
    /// </summary>
    public sealed class UiDateTimePicker : Control
    {
        private const int TimeSectionWidth = 118;
        private DateTime _value = DateTime.Now;
        private bool _hovered;
        private bool _popupOpen;
        private bool _updatingTime;
        private UiCalendarPopup? _activePopup;
        private readonly TextBox _timeBox;

        public UiDateTimePicker()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable |
                ControlStyles.UserPaint,
                true);

            _timeBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                MaxLength = 5,
                Text = _value.ToString("HH:mm", CultureInfo.InvariantCulture),
                AccessibleName = "الوقت",
                Font = FaxTheme.InputFont,
                BackColor = FaxTheme.InputBack,
                ForeColor = FaxTheme.Foreground,
                TextAlign = HorizontalAlignment.Center,
                RightToLeft = RightToLeft.No,
            };
            _timeBox.TextChanged += (_, _) =>
            {
                if (_updatingTime)
                    return;
                var text = _timeBox.Text.Trim();
                if (TimeSpan.TryParseExact(text, "hh\\:mm", CultureInfo.InvariantCulture, out var ts)
                    || TimeSpan.TryParseExact(text, "h\\:mm", CultureInfo.InvariantCulture, out ts))
                {
                    var newVal = _value.Date.Add(ts);
                    if (_value != newVal)
                    {
                        _value = newVal;
                        ValueChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
            };
            _timeBox.LostFocus += (_, _) =>
            {
                var normalized = _value.ToString("HH:mm", CultureInfo.InvariantCulture);
                if (!string.Equals(_timeBox.Text, normalized, StringComparison.Ordinal))
                    SetTimeText(normalized);
                Invalidate();
            };
            _timeBox.GotFocus += (_, _) => Invalidate();
            _timeBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    ToggleCalendarPopup();
                }
            };

            RightToLeft = RightToLeft.Yes;
            Font = FaxTheme.InputFont;
            Height = FaxTheme.ControlHeight;
            MinimumSize = new Size(200, FaxTheme.ControlHeight);
            Size = new Size(260, FaxTheme.ControlHeight);
            Cursor = Cursors.Hand;
            TabStop = true;

            Controls.Add(_timeBox);
        }

        public event EventHandler? ValueChanged;

        public DateTime Value
        {
            get => _value;
            set
            {
                if (_value == value) return;
                _value = value;
                SetTimeText(_value.ToString("HH:mm", CultureInfo.InvariantCulture));
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        // Compat no-ops with DateTimePicker API surface
        public DateTimePickerFormat Format { get; set; } = DateTimePickerFormat.Custom;
        public string CustomFormat { get; set; } = "yyyy-MM-dd HH:mm";
        public bool ShowCheckBox { get; set; }
        public bool Checked { get; set; } = true;

        private void SetTimeText(string text)
        {
            _updatingTime = true;
            try
            {
                _timeBox.Text = text;
            }
            finally
            {
                _updatingTime = false;
            }
        }

        private Rectangle BodyRect()
        {
            return new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
        }

        private int TimeWidth()
        {
            return Math.Min(TimeSectionWidth, Math.Max(72, Width / 3));
        }

        private Rectangle DateArea()
        {
            var body = BodyRect();
            var left = body.Left + TimeWidth();
            return new Rectangle(left, body.Top, Math.Max(1, body.Right - left), body.Height);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutTimeBox();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            LayoutTimeBox();
        }

        private void LayoutTimeBox()
        {
            if (_timeBox == null)
                return;
            var body = BodyRect();
            var timeW = TimeWidth();
            var boxX = body.Left + 34;
            var boxW = Math.Max(24, timeW - 34 - 10);
            var boxH = Math.Max(16, _timeBox.PreferredHeight);
            var boxY = body.Top + Math.Max(0, (body.Height - boxH) / 2);
            _timeBox.SetBounds(boxX, boxY, boxW, boxH);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (_timeBox != null)
            {
                _timeBox.Enabled = Enabled;
                _timeBox.BackColor = Enabled ? FaxTheme.InputBack : FaxTheme.SurfaceMuted;
                _timeBox.ForeColor = Enabled ? FaxTheme.Foreground : FaxTheme.MutedForeground;
            }
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            if (DateArea().Contains(e.Location))
            {
                Focus();
                ToggleCalendarPopup();
            }
            else
            {
                _timeBox.Focus();
                _timeBox.SelectionStart = _timeBox.TextLength;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                ToggleCalendarPopup();
            }
        }

        private void ToggleCalendarPopup()
        {
            if (!Enabled) return;
            if (_popupOpen && _activePopup != null) { _activePopup.Close(); return; }

            var initial = _value.Year >= 1900 ? _value.Date : DateTime.Today;
            var popup = new UiCalendarPopup(
                initial,
                showClear: false,
                onDateSelected: date =>
                {
                    var newVal = date.Date.Add(_value.TimeOfDay);
                    if (_value != newVal)
                    {
                        _value = newVal;
                        Invalidate();
                        ValueChanged?.Invoke(this, EventArgs.Empty);
                    }
                },
                onClear: null);

            popup.Closed += (_, _) =>
            {
                _popupOpen = false;
                if (ReferenceEquals(_activePopup, popup)) _activePopup = null;
                if (!IsDisposed) Invalidate();
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke((Action)(() => { if (!popup.IsDisposed) popup.Dispose(); }));
            };

            _activePopup = popup;
            _popupOpen = true;
            Invalidate();

            var popupWidth = popup.GetPreferredSize(Size.Empty).Width;
            var screen = Screen.FromControl(this).WorkingArea;
            var origin = PointToScreen(new Point(Width - popupWidth, Height + 4));
            if (origin.X < screen.Left + 8) origin.X = screen.Left + 8;
            if (origin.X + popupWidth > screen.Right - 8) origin.X = Math.Max(screen.Left + 8, screen.Right - popupWidth - 8);
            var popupHeight = popup.GetPreferredSize(Size.Empty).Height;
            if (origin.Y + popupHeight > screen.Bottom - 8)
            {
                var above = PointToScreen(new Point(0, -popupHeight - 4)).Y;
                origin.Y = Math.Max(screen.Top + 8, above);
            }
            popup.Show(origin);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var body = BodyRect();
            var active = Enabled && (_popupOpen || _timeBox.Focused || Focused);
            var back = Enabled ? FaxTheme.InputBack : FaxTheme.SurfaceMuted;
            var border = !Enabled
                ? FaxTheme.InputBorder
                : active ? FaxTheme.Primary : _hovered ? FaxTheme.PrimaryHover : FaxTheme.InputBorder;

            using (var path = FaxTheme.CreateRoundedRect(body, FaxTheme.RadiusControl))
            {
                using (var bg = new SolidBrush(back)) g.FillPath(bg, path);
                using var pen = new Pen(border, active ? 1.5f : 1f);
                g.DrawPath(pen, path);
            }

            var timeW = TimeWidth();
            var dividerX = body.Left + timeW;
            using (var sepPen = new Pen(FaxTheme.Border, 1f))
                g.DrawLine(sepPen, dividerX, body.Top + 9, dividerX, body.Bottom - 9);

            var iconColor = !Enabled
                ? FaxTheme.MutedForeground
                : active ? FaxTheme.Primary : FaxTheme.MutedForeground;

            // Clock icon beside the time area (visual left).
            var clockRect = new Rectangle(body.Left + 10, body.Top, 20, body.Height);
            UiIcons.DrawGlyph(g, UiIcons.Clock, 10f, clockRect, iconColor);

            // Calendar icon at the visual right edge, date text to its left.
            var calRect = new Rectangle(body.Right - 10 - 22, body.Top, 22, body.Height);
            UiIcons.DrawGlyph(g, UiIcons.CalendarDays, 10.5f, calRect, iconColor);

            var dateText = "\u200E" + _value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var textLeft = dividerX + 10;
            var textRight = calRect.Left - 6;
            var textRect = new Rectangle(textLeft, body.Top, Math.Max(1, textRight - textLeft), body.Height);
            TextRenderer.DrawText(
                g,
                dateText,
                Font,
                textRect,
                Enabled ? FaxTheme.Foreground : FaxTheme.MutedForeground,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _activePopup != null)
            {
                _activePopup.Dispose();
                _activePopup = null;
            }
            base.Dispose(disposing);
        }
    }

    public sealed class UiCheckBox : CheckBox
    {
        public UiCheckBox()
        {
            RightToLeft = RightToLeft.Yes;
            Font = FaxTheme.Body;
            ForeColor = FaxTheme.Foreground;
            BackColor = Color.Transparent;
            AutoSize = true;
            Cursor = Cursors.Hand;
        }
    }

    public sealed class UiSwitch : Panel
    {
        private const int TrackWidth = 50;
        private const int TrackHeight = 26;
        private const int KnobInset = 3;
        private const int TextGap = 10;

        private bool _checked;
        private bool _hovered;
        private bool _pressed;

        public UiSwitch()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.Selectable |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            BackColor = Color.Transparent;
            Height = FaxTheme.CompactControlHeight;
            AutoSize = false;
            Font = FaxTheme.BodyBold;
            ForeColor = FaxTheme.Foreground;
            Cursor = Cursors.Hand;
        }

        public event EventHandler? CheckedChanged;

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public override string Text
        {
            get => base.Text;
            set { base.Text = value ?? string.Empty; Invalidate(); }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Focus();
            Checked = !Checked;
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

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                Checked = !Checked;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            base.OnPaintBackground(e);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var track = new Rectangle(
                Math.Max(0, Width - TrackWidth - 2),
                Math.Max(0, (Height - TrackHeight) / 2),
                Math.Min(TrackWidth, Math.Max(1, Width)),
                Math.Min(TrackHeight, Math.Max(1, Height)));

            var trackOn = _hovered ? FaxTheme.PrimaryHover : FaxTheme.Primary;
            var trackOff = _hovered ? FaxTheme.BorderStrong : FaxTheme.Border;
            var trackColor = _checked ? trackOn : trackOff;

            using (var path = FaxTheme.CreateRoundedRect(track, TrackHeight / 2))
            {
                using (var brush = new SolidBrush(trackColor))
                    g.FillPath(brush, path);

                if (Focused)
                {
                    var focusRect = Rectangle.Inflate(track, 2, 2);
                    using var focusPath = FaxTheme.CreateRoundedRect(focusRect, TrackHeight / 2 + 2);
                    using var focusPen = new Pen(Color.FromArgb(150, FaxTheme.Primary), 1.6f);
                    g.DrawPath(focusPen, focusPath);
                }
            }

            var knobSize = Math.Max(8, track.Height - KnobInset * 2);
            var knobX = _checked
                ? track.Right - KnobInset - knobSize
                : track.Left + KnobInset;
            if (_pressed && _checked) knobX -= 2;
            var knob = new Rectangle(knobX, track.Top + KnobInset, knobSize, knobSize);
            using (var knobBrush = new SolidBrush(Color.White))
                g.FillEllipse(knobBrush, knob);

            // Text sits directly beside the switch (to its left in RTL).
            if (!string.IsNullOrEmpty(Text))
            {
                var textRect = new Rectangle(2, 0, Math.Max(1, track.Left - TextGap - 2), Height);
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    textRect,
                    Enabled ? ForeColor : FaxTheme.MutedForeground,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
