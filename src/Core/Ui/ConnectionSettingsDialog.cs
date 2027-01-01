using System;
using System.Drawing;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.Core.Ui
{
    /// <summary>
    /// Small themed dialog used by the login windows to change the server address (IP).
    /// The caller applies <see cref="HostText"/> to its connection settings.
    /// </summary>
    public sealed class ConnectionSettingsDialog : FaxForm
    {
        private const int DialogWidth = 470;
        private const int DialogHeight = 300;
        private const int ContentPaddingX = 32;

        private readonly UiCard _card;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly UiBanner _banner;
        private readonly UiField _hostField;
        private readonly UiInput _hostInput;
        private readonly Label _hint;
        private readonly FlowLayoutPanel _actions;
        private readonly UiButton _saveButton;
        private readonly UiButton _cancelButton;
        private bool _layingOut;

        public ConnectionSettingsDialog(string? initialHost)
        {
            Text = "إعدادات الاتصال";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(DialogWidth, DialogHeight);
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(0);
            BackColor = FaxTheme.Background;

            _card = new UiCard
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0)
            };

            _title = new Label
            {
                Font = FaxTheme.HeadingMd,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = "إعدادات الاتصال",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            _subtitle = new Label
            {
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = "حدّد عنوان خادم FaxTracker API (IP أو اسم المضيف).",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            _banner = new UiBanner { Dock = DockStyle.None };

            _hostInput = new UiInput
            {
                AccessibleName = "عنوان الخادم (IP)",
                MaxLength = 255,
                Text = initialHost ?? string.Empty
            };
            _hostField = new UiField("عنوان الخادم (IP)", _hostInput);

            _hint = new Label
            {
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = "مثال: 192.168.1.10 أو 192.168.1.10:5080",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            _actions = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 4, 0, 0),
                Margin = new Padding(0)
            };

            _saveButton = new UiButton
            {
                Text = "حفظ",
                IconGlyph = UiIcons.FloppyDisk,
                Variant = UiButtonVariant.Primary,
                Width = 120,
                Margin = new Padding(0, 0, 8, 0)
            };
            _saveButton.Click += (_, _) => Save();

            _cancelButton = new UiButton
            {
                Text = "إلغاء",
                Variant = UiButtonVariant.Outline,
                Width = 104,
                DialogResult = DialogResult.Cancel,
                Margin = new Padding(0)
            };
            _cancelButton.Click += (_, _) => Close();

            _actions.Controls.Add(_saveButton);
            _actions.Controls.Add(_cancelButton);

            _card.Controls.Add(_title);
            _card.Controls.Add(_subtitle);
            _card.Controls.Add(_banner);
            _card.Controls.Add(_hostField);
            _card.Controls.Add(_hint);
            _card.Controls.Add(_actions);
            Controls.Add(_card);

            AcceptButton = _saveButton;
            CancelButton = _cancelButton;

            _card.Resize += (_, _) => LayoutContent();
            _hostField.SizeChanged += (_, _) => LayoutContent();
            _banner.SizeChanged += (_, _) => LayoutContent();
            Shown += (_, _) =>
            {
                LayoutContent();
                _hostInput.FocusInput();
                _hostInput.Focus();
            };

            LayoutContent();
        }

        /// <summary>The host text entered by the user, trimmed.</summary>
        public string HostText { get; private set; } = string.Empty;

        private void LayoutContent()
        {
            if (_layingOut || _card == null)
                return;

            _layingOut = true;
            try
            {
                var contentWidth = Math.Max(200, _card.ClientSize.Width - ContentPaddingX * 2);
                var x = ContentPaddingX;
                var y = 26;

                _title.SetBounds(x, y, contentWidth, 34);
                y += 34;

                _subtitle.SetBounds(x, y, contentWidth, 22);
                y += 22 + 16;

                if (_banner.Visible)
                {
                    _banner.Width = contentWidth;
                    var bannerHeight = _banner.Height;
                    _banner.SetBounds(x, y, contentWidth, bannerHeight);
                    y += bannerHeight + 12;
                }
                else
                {
                    _banner.SetBounds(x, y, contentWidth, 44);
                }

                _hostField.SetBounds(x, y, contentWidth, _hostField.Height);
                y += _hostField.Height + 2;

                _hint.SetBounds(x, y, contentWidth, 20);

                var actionsHeight = 46;
                var actionsTop = Math.Max(y + 24, _card.ClientSize.Height - actionsHeight - 22);
                _actions.SetBounds(x, actionsTop, contentWidth, actionsHeight);
            }
            finally
            {
                _layingOut = false;
            }
        }

        private void Save()
        {
            _banner.Clear();
            _hostInput.SetError(null);

            var text = _hostInput.Text.Trim();
            var error = ValidateHost(text);
            if (error != null)
            {
                _banner.ShowMessage(UiBannerKind.Danger, error);
                LayoutContent();
                _hostInput.FocusInput();
                return;
            }

            HostText = text;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static string? ValidateHost(string text)
        {
            if (text.Length == 0)
                return "أدخل عنوان الخادم (IP).";

            var value = text;
            if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                value = value.Substring("http://".Length);
            else if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                value = value.Substring("https://".Length);
            value = value.TrimEnd('/');

            if (value.Length == 0 || value.IndexOf(' ') >= 0 || value.IndexOf('\t') >= 0)
                return "العنوان غير صالح. أدخل عنوان IP أو اسم مضيف بدون مسافات.";

            var colon = value.LastIndexOf(':');
            if (colon >= 0)
            {
                if (colon == 0 || colon == value.Length - 1)
                    return "العنوان غير صالح. مثال صحيح: 192.168.1.10:5080";
                var portText = value.Substring(colon + 1);
                if (!int.TryParse(portText, out var port) || port <= 0 || port > 65535)
                    return "رقم المنفذ غير صالح. أدخل رقماً بين 1 و 65535.";
            }

            return null;
        }
    }
}
