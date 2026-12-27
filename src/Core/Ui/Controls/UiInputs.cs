using System;
using System.Drawing;
using System.Drawing.Drawing2D;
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
                ControlStyles.UserPaint,
                true);

            RightToLeft = RightToLeft.Yes;
            BackColor = FaxTheme.Surface;
            Size = new Size(260, FaxTheme.ControlHeight);
            MinimumSize = new Size(120, FaxTheme.ControlHeight);
            Padding = new Padding(10, 8, 10, 6);

            _textBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Top,
                Font = FaxTheme.Body,
                BackColor = FaxTheme.Surface,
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
                _textBox.BackColor = value ? FaxTheme.SurfaceMuted : FaxTheme.Surface;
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
            g.Clear(FaxTheme.ResolveOpaqueBackColor(Parent));

            var boxHeight = _hasError ? Math.Max(FaxTheme.ControlHeight, Height - 20) : Height - 2;
            var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, boxHeight - 2));
            var back = _textBox.ReadOnly || !Enabled ? FaxTheme.SurfaceMuted : FaxTheme.Surface;
            var border = _hasError
                ? FaxTheme.Danger
                : _focused ? FaxTheme.Primary : FaxTheme.BorderStrong;

            using var path = FaxTheme.CreateRoundedRect(rect, FaxTheme.RadiusControl);
            using (var brush = new SolidBrush(back))
                g.FillPath(brush, path);
            using var pen = new Pen(border, _focused || _hasError ? 1.5f : 1f);
            g.DrawPath(pen, path);
        }
    }

    public sealed class UiComboBox : ComboBox
    {
        public UiComboBox()
        {
            RightToLeft = RightToLeft.Yes;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Standard;
            Font = FaxTheme.Body;
            BackColor = FaxTheme.Surface;
            ForeColor = FaxTheme.Foreground;
            Height = FaxTheme.ControlHeight;
        }
    }

    public sealed class UiDatePicker : DateTimePicker
    {
        public UiDatePicker()
        {
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            Font = FaxTheme.Body;
            Format = DateTimePickerFormat.Short;
            Height = FaxTheme.ControlHeight;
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
        private readonly ReaLTaiizor.Controls.HopeSwitch _switch;
        private readonly Label _label;

        public UiSwitch()
        {
            RightToLeft = RightToLeft.Yes;
            BackColor = Color.Transparent;
            Height = FaxTheme.CompactControlHeight;
            AutoSize = true;

            _switch = new ReaLTaiizor.Controls.HopeSwitch
            {
                Dock = DockStyle.Left,
                Width = 56,
                BaseColor = FaxTheme.Surface,
                BaseOnColor = FaxTheme.Primary,
                BaseOffColor = FaxTheme.BorderStrong,
                Cursor = Cursors.Hand
            };
            _switch.CheckedChanged += (s, e) => CheckedChanged?.Invoke(this, e);

            _label = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Font = FaxTheme.BodyBold,
                ForeColor = FaxTheme.Foreground,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(FaxTheme.Space2, 0, FaxTheme.Space2, 0),
                Cursor = Cursors.Hand
            };
            _label.Click += (_, _) => Checked = !Checked;

            Controls.Add(_label);
            Controls.Add(_switch);
        }

        public event EventHandler? CheckedChanged;

        public bool Checked
        {
            get => _switch.Checked;
            set => _switch.Checked = value;
        }

        public override string Text
        {
            get => _label.Text;
            set => _label.Text = value ?? string.Empty;
        }
    }
}
