using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    /// <summary>
    /// Modern Earthy themed calendar dropdown popup with Arabic month/day names,
    /// month/year navigation, today ring, Dark Brown selection, and safe deferred closing.
    /// </summary>
    internal sealed class UiCalendarPopup : ToolStripDropDown
    {
        private static readonly string[] ArabicMonths =
        {
            "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو",
            "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"
        };

        // Week starts on Saturday (Egypt/Arabic calendar convention)
        private static readonly string[] DayHeaders = { "س", "ح", "ن", "ث", "ر", "خ", "ج" };

        private readonly Action<DateTime> _onDateSelected;
        private readonly Action? _onClear;
        private readonly Label _monthYearLabel;
        private readonly CalendarGridControl _calendarGrid;
        private DateTime _viewMonth;
        private DateTime _selectedDate;

        public UiCalendarPopup(
            DateTime initialDate,
            bool showClear,
            Action<DateTime> onDateSelected,
            Action? onClear = null)
        {
            _selectedDate = initialDate.Date;
            _viewMonth = new DateTime(_selectedDate.Year, _selectedDate.Month, 1);
            _onDateSelected = onDateSelected;
            _onClear = onClear;

            AutoSize = true;
            DropShadowEnabled = true;
            Margin = Padding.Empty;
            Padding = Padding.Empty;
            BackColor = FaxTheme.Surface;
            RightToLeft = RightToLeft.Yes;

            const int popupWidth = 296;
            const int headerH = 48;
            const int gridH = 228;
            const int footerH = 48;
            var totalH = headerH + gridH + footerH + 2;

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

            // Header bar with month/year title & navigation buttons
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = headerH,
                BackColor = FaxTheme.Secondary,
                Padding = new Padding(8, 6, 8, 6)
            };

            var prevBtn = new HeaderIconButton(UiIcons.ChevronRight, "الشهر السابق");
            prevBtn.Dock = DockStyle.Right;
            prevBtn.Click += (_, _) => ChangeMonth(-1);

            var nextBtn = new HeaderIconButton(UiIcons.ChevronLeft, "الشهر التالي");
            nextBtn.Dock = DockStyle.Left;
            nextBtn.Click += (_, _) => ChangeMonth(1);

            _monthYearLabel = new Label
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.ButtonFont,
                ForeColor = FaxTheme.SidebarText,
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            header.Controls.Add(_monthYearLabel);
            header.Controls.Add(prevBtn);
            header.Controls.Add(nextBtn);

            // Calendar day grid
            _calendarGrid = new CalendarGridControl
            {
                Dock = DockStyle.Fill,
                BackColor = FaxTheme.Surface
            };
            _calendarGrid.DayClicked += (_, date) =>
            {
                _selectedDate = date;
                _onDateSelected(date);
                CloseDeferred();
            };

            // Footer bar with "اليوم" and optional "مسح"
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

            var todayBtn = new UiButton
            {
                Text = "اليوم",
                Variant = UiButtonVariant.Primary,
                Height = 34,
                Width = 92,
                Dock = DockStyle.Right
            };
            todayBtn.Click += (_, _) =>
            {
                _onDateSelected(DateTime.Today);
                CloseDeferred();
            };
            footer.Controls.Add(todayBtn);

            if (showClear && _onClear != null)
            {
                var clearBtn = new UiButton
                {
                    Text = "مسح",
                    Variant = UiButtonVariant.Outline,
                    Height = 34,
                    Width = 82,
                    Dock = DockStyle.Left
                };
                clearBtn.Click += (_, _) =>
                {
                    _onClear();
                    CloseDeferred();
                };
                footer.Controls.Add(clearBtn);
            }

            container.Controls.Add(_calendarGrid);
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

            RefreshView();
        }

        private void ChangeMonth(int delta)
        {
            var next = _viewMonth.AddMonths(delta);
            if (next.Year < 1900 || next.Year > 2100)
                return;
            _viewMonth = next;
            RefreshView();
        }

        private void RefreshView()
        {
            _monthYearLabel.Text = $"{ArabicMonths[_viewMonth.Month - 1]}  {_viewMonth.Year}";
            _calendarGrid.SetMonth(_viewMonth, _selectedDate);
        }

        private void CloseDeferred()
        {
            if (!IsDisposed && IsHandleCreated)
                BeginInvoke((Action)(() => { if (!IsDisposed) Close(); }));
            else if (!IsDisposed)
                Close();
        }

        private sealed class HeaderIconButton : Control
        {
            private readonly string _glyph;
            private bool _hovered;

            public HeaderIconButton(string glyph, string accessibleName)
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.UserPaint,
                    true);
                _glyph = glyph;
                AccessibleName = accessibleName;
                Width = 34;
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
                g.Clear(FaxTheme.Secondary);

                var rect = new Rectangle(2, 2, Math.Max(1, Width - 5), Math.Max(1, Height - 5));
                if (_hovered)
                {
                    using var path = FaxTheme.CreateRoundedRect(rect, 7);
                    using var brush = new SolidBrush(Color.FromArgb(44, 248, 244, 237));
                    g.FillPath(brush, path);
                }

                UiIcons.DrawGlyph(g, _glyph, 10.5f, rect, FaxTheme.SidebarText);
            }
        }

        private sealed class CalendarGridControl : Control
        {
            private DateTime _viewMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            private DateTime _selectedDate = DateTime.Today;
            private readonly DateTime[] _cells = new DateTime[42];
            private int _hoverIndex = -1;

            private const int DayHeaderH = 30;
            private const int PadX = 8;
            private const int PadY = 6;

            public CalendarGridControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.UserPaint,
                    true);
                RightToLeft = RightToLeft.Yes;
                Cursor = Cursors.Hand;
            }

            public event EventHandler<DateTime>? DayClicked;

            public void SetMonth(DateTime viewMonth, DateTime selectedDate)
            {
                _viewMonth = new DateTime(viewMonth.Year, viewMonth.Month, 1);
                _selectedDate = selectedDate.Date;

                // Saturday = 0, Sunday = 1, ..., Friday = 6
                var offset = ((int)_viewMonth.DayOfWeek + 1) % 7;
                var start = _viewMonth.AddDays(-offset);
                for (var i = 0; i < 42; i++)
                    _cells[i] = start.AddDays(i);

                _hoverIndex = -1;
                Invalidate();
            }

            private Rectangle CellRect(int index)
            {
                var row = index / 7;
                var col = index % 7; // 0 = rightmost (Saturday in RTL)
                var gridW = Math.Max(1, Width - PadX * 2);
                var gridH = Math.Max(1, Height - PadY * 2 - DayHeaderH);
                var cellW = gridW / 7f;
                var cellH = gridH / 6f;

                var x = Width - PadX - (col + 1) * cellW;
                var y = PadY + DayHeaderH + row * cellH;
                return new Rectangle(
                    (int)Math.Round(x),
                    (int)Math.Round(y),
                    (int)Math.Round(cellW),
                    (int)Math.Round(cellH));
            }

            private int HitTest(Point p)
            {
                for (var i = 0; i < 42; i++)
                {
                    if (CellRect(i).Contains(p))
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
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (_hoverIndex != -1)
                {
                    _hoverIndex = -1;
                    Invalidate();
                }
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                if (e.Button != MouseButtons.Left)
                    return;

                var hit = HitTest(e.Location);
                if (hit >= 0)
                    DayClicked?.Invoke(this, _cells[hit]);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(FaxTheme.Surface);

                var gridW = Math.Max(1, Width - PadX * 2);
                var cellW = gridW / 7f;

                // Weekday headers strip
                var headerBand = new Rectangle(PadX, PadY, gridW, DayHeaderH - 4);
                using (var headerPath = FaxTheme.CreateRoundedRect(headerBand, 6))
                using (var headerBrush = new SolidBrush(FaxTheme.SurfaceMuted))
                    g.FillPath(headerBrush, headerPath);

                for (var col = 0; col < 7; col++)
                {
                    var x = Width - PadX - (col + 1) * cellW;
                    var r = new Rectangle((int)Math.Round(x), PadY, (int)Math.Round(cellW), DayHeaderH - 4);
                    TextRenderer.DrawText(
                        g,
                        DayHeaders[col],
                        FaxTheme.CaptionBold,
                        r,
                        FaxTheme.Primary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }

                // Day cells
                var today = DateTime.Today;
                for (var i = 0; i < 42; i++)
                {
                    var date = _cells[i];
                    var cell = CellRect(i);
                    var pill = Rectangle.Inflate(cell, -3, -2);
                    var inMonth = date.Month == _viewMonth.Month && date.Year == _viewMonth.Year;
                    var isSelected = date == _selectedDate;
                    var isToday = date == today;
                    var isHovered = i == _hoverIndex;

                    if (isSelected)
                    {
                        using var path = FaxTheme.CreateRoundedRect(pill, 7);
                        using var brush = new SolidBrush(FaxTheme.Primary);
                        g.FillPath(brush, path);
                    }
                    else if (isHovered)
                    {
                        using var path = FaxTheme.CreateRoundedRect(pill, 7);
                        using var brush = new SolidBrush(FaxTheme.PrimarySoft);
                        g.FillPath(brush, path);
                    }

                    if (isToday && !isSelected)
                    {
                        using var path = FaxTheme.CreateRoundedRect(pill, 7);
                        using var pen = new Pen(FaxTheme.Secondary, 1.5f);
                        g.DrawPath(pen, path);
                    }

                    var fore = isSelected
                        ? FaxTheme.SidebarText
                        : inMonth ? FaxTheme.Foreground : FaxTheme.BorderStrong;
                    var font = isSelected || isToday ? FaxTheme.TableBold : FaxTheme.TableFont;

                    TextRenderer.DrawText(
                        g,
                        date.Day.ToString(CultureInfo.InvariantCulture),
                        font,
                        pill,
                        fore,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
        }
    }
}
