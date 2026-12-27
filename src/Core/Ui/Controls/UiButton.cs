using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui.Controls
{
    public enum UiButtonVariant
    {
        Primary,
        Secondary,
        Outline,
        Ghost,
        Danger,
        Icon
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
        private DialogResult _dialogResult = DialogResult.None;

        public UiButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable |
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            Font = FaxTheme.BodyBold;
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
            var parentBack = FaxTheme.ResolveOpaqueBackColor(Parent);
            g.Clear(parentBack);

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

            TextRenderer.DrawText(g, displayText, Font, rect, fore, flags);
        }

        private (Color Back, Color Fore, Color Border) ResolvePalette(Color parentBack)
        {
            if (!Enabled || _isLoading)
                return (FaxTheme.SurfaceMuted, FaxTheme.MutedForeground, FaxTheme.Border);

            return _variant switch
            {
                UiButtonVariant.Primary => (
                    _isPressed || _isHovered ? FaxTheme.PrimaryHover : FaxTheme.Primary,
                    Color.White,
                    _isHovered ? FaxTheme.PrimaryHover : FaxTheme.Primary),

                UiButtonVariant.Danger => (
                    _isPressed || _isHovered ? FaxTheme.DangerHover : FaxTheme.Danger,
                    Color.White,
                    _isHovered ? FaxTheme.DangerHover : FaxTheme.Danger),

                UiButtonVariant.Secondary => (
                    _isHovered ? FaxTheme.Border : FaxTheme.SurfaceMuted,
                    FaxTheme.Foreground,
                    FaxTheme.Border),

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

                _ => (FaxTheme.Primary, Color.White, FaxTheme.Primary)
            };
        }
    }
}
