using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public static class UiIconCatalog
    {
        public static string ForAction(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            if (text.Contains("إضافة جنود") || text.Contains("إضافة مجند")) return UiIcons.UserPlus;
            if (text.Contains("إضافة")) return UiIcons.Plus;
            if (text.Contains("تحديث")) return UiIcons.ArrowsRotate;
            if (text.Contains("تعطيل")) return UiIcons.Ban;
            if (text.Contains("تفعيل") || text.Contains("تم العرض")) return UiIcons.CircleCheck;
            if (text.Contains("تسجيل فاكس")) return UiIcons.Plus;
            if (text.Contains("تغيير كلمة المرور")) return UiIcons.Key;
            if (text.Contains("المجندون")) return UiIcons.Users;
            if (text.Contains("بدء التشغيل")) return UiIcons.Play;
            if (text.Contains("بحث") || text.Contains("تطبيق")) return UiIcons.MagnifyingGlass;
            if (text.Contains("مسح")) return UiIcons.FilterCircleXmark;
            if (text.Contains("فلاتر") || text.Contains("فلترة")) return UiIcons.Sliders;
            if (text.Contains("حذف") || text.Contains("إزالة")) return UiIcons.TrashCan;
            if (text.Contains("استعادة")) return UiIcons.RotateLeft;
            if (text.Contains("أرشيف") || text.Contains("أرشفة")) return UiIcons.BoxArchive;
            if (text.Contains("تسليم")) return UiIcons.PaperPlane;
            if (text.Contains("طباعة")) return UiIcons.Print;
            if (text.Contains("تصدير")) return UiIcons.FileExport;
            if (text.Contains("تنزيل") || text.Contains("تحميل")) return UiIcons.Download;
            if (text.Contains("رفع")) return UiIcons.Upload;
            if (text.Contains("إرفاق")) return UiIcons.Paperclip;
            if (text.Contains("نسخ احتياطي")) return UiIcons.Database;
            if (text.Contains("جدولة")) return UiIcons.CalendarDays;
            if (text.Contains("استعراض")) return UiIcons.FolderOpen;
            if (text.Contains("استبدال")) return UiIcons.ArrowRightArrowLeft;
            if (text.Contains("تعديل")) return UiIcons.PenToSquare;
            if (text.Contains("فتح")) return UiIcons.UpRightFromSquare;
            if (text.Contains("معاينة") || text.Contains("عرض")) return UiIcons.Eye;
            if (text.Contains("إغلاق") || text.Contains("إلغاء")) return UiIcons.Xmark;
            if (text.Contains("حفظ")) return UiIcons.FloppyDisk;
            if (text.Contains("التالي")) return UiIcons.ChevronLeft;
            if (text.Contains("السابق")) return UiIcons.ChevronRight;
            if (text.Contains("قيد الانتظار")) return UiIcons.Clock;
            if (text.Contains("الكل")) return UiIcons.LayerGroup;
            if (text.Contains("إعدادات")) return UiIcons.Gear;
            if (text.Contains("دخول")) return UiIcons.RightToBracket;
            if (text.Contains("خروج")) return UiIcons.RightFromBracket;
            return string.Empty;
        }

        public static Image? CreateImageForAction(string text, Color color)
        {
            var glyph = ForAction(text);
            if (string.IsNullOrEmpty(glyph))
                return null;

            return UiIcons.CreateBitmap(glyph, 20, 10.5f, color);
        }
    }

    public enum UiButtonVariant
    {
        Primary,
        Secondary,
        Outline,
        Ghost,
        Danger,
        Icon,
        IconPlain
    }

    public sealed class UiButton : Control, IButtonControl
    {
        private UiButtonVariant _variant = UiButtonVariant.Primary;
        private bool _isHovered;
        private bool _isPressed;
        private bool _isLoading;
        private bool _isDefault;
        private string _idleText = string.Empty;
        private string _loadingText = "جارٍ التنفيذ...";
        private string? _iconGlyph;
        private bool _iconAboveText;
        private DialogResult _dialogResult = DialogResult.None;

        public UiButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            Font = FaxTheme.ButtonFont;
            Cursor = Cursors.Hand;
            MinimumSize = new Size(36, FaxTheme.ControlHeight);
            Size = new Size(128, FaxTheme.ControlHeight);
            Padding = new Padding(FaxTheme.Space4, 0, FaxTheme.Space4, 0);
        }

        [DefaultValue(UiButtonVariant.Primary)]
        public UiButtonVariant Variant
        {
            get => _variant;
            set { _variant = value; Invalidate(); }
        }

        [DefaultValue(false)]
        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                if (_isLoading == value) return;
                _isLoading = value;
                Cursor = _isLoading ? Cursors.WaitCursor : Cursors.Hand;
                Invalidate();
            }
        }

        [DefaultValue("جارٍ التنفيذ...")]
        public string LoadingText
        {
            get => _loadingText;
            set { _loadingText = value ?? "جارٍ التنفيذ..."; Invalidate(); }
        }

        public override string Text
        {
            get => base.Text;
            set
            {
                _idleText = value ?? string.Empty;
                base.Text = _idleText;
                Invalidate();
            }
        }

        [DefaultValue(null)]
        public string? IconGlyph
        {
            get => _iconGlyph;
            set { _iconGlyph = value; Invalidate(); }
        }

        [DefaultValue(false)]
        public bool IconAboveText
        {
            get => _iconAboveText;
            set { _iconAboveText = value; Invalidate(); }
        }

        [DefaultValue(DialogResult.None)]
        public DialogResult DialogResult
        {
            get => _dialogResult;
            set => _dialogResult = value;
        }

        public void NotifyDefault(bool value)
        {
            if (_isDefault == value) return;
            _isDefault = value;
            Invalidate();
        }

        public static int MeasureIdealWidth(string text, Font font, string? iconGlyph = null, int extraPadding = 28, int minWidth = 96)
        {
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft;
            var textWidth = TextRenderer.MeasureText(text ?? string.Empty, font, Size.Empty, flags).Width;
            var icon = iconGlyph ?? UiIconCatalog.ForAction(text ?? string.Empty);
            var iconExtra = string.IsNullOrEmpty(icon) ? 0 : 25;
            return Math.Max(minWidth, textWidth + iconExtra + extraPadding);
        }

        public void FitWidth(int minWidth = 96, int extraPadding = 28)
        {
            Width = MeasureIdealWidth(_idleText, Font, _iconGlyph, extraPadding, minWidth);
        }

        public void PerformClick()
        {
            if (CanSelect && Enabled && !_isLoading)
                OnClick(EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            if (_isLoading || !Enabled)
                return;

            base.OnClick(e);
            if (_dialogResult != DialogResult.None)
            {
                var form = FindForm();
                if (form != null)
                    form.DialogResult = _dialogResult;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _isHovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _isHovered = false;
            _isPressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled && !_isLoading)
            {
                Focus();
                _isPressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _isPressed = false;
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
            if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && Enabled && !_isLoading)
            {
                e.Handled = true;
                PerformClick();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Color parentBack;
            if (BackColor == Color.Transparent)
            {
                // Transparent parent surface (e.g. a glass card): paint the parent behind the rounded face.
                base.OnPaintBackground(e);
                parentBack = FaxTheme.Surface;
            }
            else
            {
                parentBack = FaxTheme.ResolveOpaqueBackColor(Parent);
                g.Clear(parentBack);
            }

            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            var (back, fore, border) = ResolvePalette(parentBack);

            using (var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusControl))
            {
                using (var brush = new SolidBrush(back))
                    g.FillPath(brush, path);

                if (border.A > 0)
                {
                    using var pen = new Pen(border, 1f);
                    g.DrawPath(pen, path);
                }
            }

            if (Focused)
            {
                var focusRect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                using var focusPath = FaxTheme.CreateRoundedRect(focusRect, FaxTheme.RadiusControl + 1);
                using var focusPen = new Pen(Color.FromArgb(140, FaxTheme.Primary), 2f);
                g.DrawPath(focusPen, focusPath);
            }

            var displayText = _isLoading ? _loadingText : _idleText;
            var flags = TextFormatFlags.HorizontalCenter |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.EndEllipsis |
                        TextFormatFlags.RightToLeft;
            var icon = _iconGlyph ?? UiIconCatalog.ForAction(_idleText);
            var contentRect = _isPressed && Enabled && !_isLoading
                ? new Rectangle(rect.X, rect.Y + 1, rect.Width, Math.Max(1, rect.Height - 1))
                : rect;

            if (string.IsNullOrEmpty(icon))
            {
                TextRenderer.DrawText(g, displayText, Font, contentRect, fore, flags);
            }
            else if (string.IsNullOrEmpty(displayText))
            {
                // Icon-only button: center the glyph inside the button face.
                var glyphSize = Math.Max(10f, Math.Min(22f, Math.Min(contentRect.Width, contentRect.Height) * 0.45f));
                UiIcons.DrawGlyph(g, icon, glyphSize, contentRect, fore);
            }
            else if (_iconAboveText)
            {
                var iconHeight = Math.Max(1, (int)(contentRect.Height * 0.66f));
                var iconRect = new Rectangle(contentRect.X, contentRect.Y + 4, contentRect.Width, iconHeight);
                var iconSize = Math.Max(20f, Math.Min(46f, contentRect.Height * 0.34f));
                UiIcons.DrawGlyph(g, icon, iconSize, iconRect, fore);
                var labelRect = new Rectangle(contentRect.X + 8, contentRect.Y + iconHeight, Math.Max(1, contentRect.Width - 16), Math.Max(1, contentRect.Height - iconHeight - 4));
                TextRenderer.DrawText(g, displayText, Font, labelRect, fore,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.RightToLeft);
            }
            else
            {
                const int iconWidth = 18;
                const int gap = 7;
                var innerWidth = Math.Max(1, contentRect.Width - 12);
                var textWidth = TextRenderer.MeasureText(displayText, Font, new Size(innerWidth, contentRect.Height),
                    TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix).Width;
                if (innerWidth < textWidth + iconWidth + gap)
                {
                    // Drop the icon on very tight buttons so Arabic text is not truncated.
                    TextRenderer.DrawText(g, displayText, Font, contentRect, fore, flags);
                }
                else
                {
                    var groupWidth = textWidth + iconWidth + gap;
                    var groupLeft = contentRect.Left + (contentRect.Width - groupWidth) / 2;
                    var iconRect = new Rectangle(groupLeft + groupWidth - iconWidth, contentRect.Y, iconWidth, contentRect.Height);
                    var textRect = new Rectangle(groupLeft, contentRect.Y, Math.Max(1, textWidth), contentRect.Height);
                    TextRenderer.DrawText(g, displayText, Font, textRect, fore, flags);
                    UiIcons.DrawGlyph(g, icon, 10.5f, iconRect, fore);
                }
            }
        }

        private (Color Back, Color Fore, Color Border) ResolvePalette(Color parentBack)
        {
            if (!Enabled || _isLoading)
                return (FaxTheme.SurfaceMuted, FaxTheme.MutedForeground, FaxTheme.Border);
            if (_isPressed)
                return (FaxTheme.ActivePressed, Color.White, FaxTheme.ActivePressed);

            return _variant switch
            {
                UiButtonVariant.Primary => (
                    _isHovered ? FaxTheme.PrimaryHover : FaxTheme.Primary,
                    FaxTheme.SidebarText,
                    _isHovered ? FaxTheme.PrimaryHover : FaxTheme.Primary),

                UiButtonVariant.Danger => (
                    _isHovered ? FaxTheme.DangerHover : FaxTheme.Danger,
                    Color.White,
                    _isHovered ? FaxTheme.DangerHover : FaxTheme.Danger),

                UiButtonVariant.Secondary => (
                    _isHovered ? FaxTheme.PrimaryHover : FaxTheme.Secondary,
                    FaxTheme.SidebarText,
                    _isHovered ? FaxTheme.PrimaryHover : FaxTheme.Secondary),

                UiButtonVariant.Outline => (
                    _isHovered ? FaxTheme.PrimarySoft : FaxTheme.Surface,
                    _isHovered ? FaxTheme.Primary : FaxTheme.Foreground,
                    _isHovered ? FaxTheme.Primary : FaxTheme.BorderStrong),

                UiButtonVariant.Ghost => (
                    _isHovered ? FaxTheme.PrimarySoft : parentBack,
                    _isHovered ? FaxTheme.Primary : FaxTheme.Foreground,
                    _isHovered ? FaxTheme.PrimarySoft : parentBack),

                UiButtonVariant.Icon => (
                    _isHovered ? FaxTheme.PrimarySoft : FaxTheme.Surface,
                    _isHovered ? FaxTheme.Primary : FaxTheme.MutedForeground,
                    FaxTheme.Border),

                UiButtonVariant.IconPlain => (
                    _isPressed
                        ? Color.FromArgb(70, 255, 255, 255)
                        : _isHovered ? Color.FromArgb(46, 255, 255, 255) : Color.Transparent,
                    Color.White,
                    Color.Transparent),

                _ => (FaxTheme.Primary, FaxTheme.SidebarText, FaxTheme.Primary)
            };
        }
    }
}
