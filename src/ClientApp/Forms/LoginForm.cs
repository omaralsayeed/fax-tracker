using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Contracts;
using FaxTracker.Core.Api;
using FaxTracker.Core.Data;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ClientApp.Forms
{
    internal sealed class LoginForm : FaxForm
    {
        private const int CardWidth = 468;
        private const int CardPaddingX = 34;

        private readonly UiInput _hostInput;
        private readonly UiInput _usernameInput;
        private readonly UiInput _passwordInput;
        private readonly UiCheckBox _rememberCheck;
        private readonly UiBanner _banner;
        private readonly UiButton _loginButton;
        private readonly UiButton _cancelButton;
        private readonly UiCard _card;
        private readonly ClientConnectionSettings _config;

        private readonly UiBrandMark _brandMark;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly UiField _hostField;
        private readonly UiField _userField;
        private readonly UiField _passField;
        private readonly Panel _actions;
        private readonly Label _footerHint;
        private bool _layingOut;

        public LoginForm()
        {
            Text = "تسجيل الدخول — نسخة الفرع";
            MinimumSize = new Size(FaxTheme.MinWindowWidth, FaxTheme.MinWindowHeight);
            ClientSize = new Size(1060, 760);
            StartPosition = FormStartPosition.CenterScreen;
            Padding = new Padding(0);

            _config = ClientConnectionSettings.Load();

            _card = new UiCard
            {
                Size = new Size(CardWidth, 500),
                Padding = new Padding(0)
            };

            _brandMark = new UiBrandMark
            {
                Size = new Size(56, 56)
            };

            _title = new Label
            {
                Font = FaxTheme.HeadingLg,
                ForeColor = FaxTheme.Foreground,
                Text = "نظام متابعة الفاكسات",
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            _subtitle = new Label
            {
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                Text = "نسخة الفرع — الدخول بحساب الفرع",
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            _banner = new UiBanner { Dock = DockStyle.None };

            _hostInput = new UiInput
            {
                Text = _config.DisplayHost,
                AccessibleName = "عنوان الخادم"
            };
            _hostField = new UiField("عنوان الخادم (IP أو IP:منفذ)", _hostInput);

            _usernameInput = new UiInput
            {
                AccessibleName = "اسم مستخدم الفرع",
                MaxLength = 32
            };
            _userField = new UiField("اسم مستخدم الفرع", _usernameInput);

            _passwordInput = new UiInput
            {
                UseSystemPasswordChar = true,
                AccessibleName = "كلمة المرور"
            };
            _passwordInput.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    await TryLoginAsync();
                }
            };
            _passField = new UiField("كلمة المرور", _passwordInput);

            _rememberCheck = new UiCheckBox
            {
                Text = "تذكر بيانات الدخول على هذا الجهاز",
                AccessibleName = "تذكر بيانات الدخول",
                AutoSize = false,
                Height = 28
            };

            _actions = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 4, 0, 0),
                Margin = new Padding(0)
            };

            _loginButton = new UiButton
            {
                Text = "دخول",
                LoadingText = "جارٍ التحقق...",
                Variant = UiButtonVariant.Primary,
                Width = 140,
                Margin = new Padding(0, 0, 8, 0)
            };
            _loginButton.Click += async (_, _) => await TryLoginAsync();

            _cancelButton = new UiButton
            {
                Text = "إغلاق",
                Variant = UiButtonVariant.Outline,
                DialogResult = DialogResult.Cancel,
                Width = 100,
                Margin = new Padding(0)
            };
            _cancelButton.Click += (_, _) => Close();

            _actions.Controls.Add(_loginButton);
            _actions.Controls.Add(_cancelButton);

            _footerHint = new Label
            {
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                Text = "تُحفظ بيانات الدخول مشفّرة على هذا الجهاز عند اختيار «تذكر» فقط.",
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            AcceptButton = _loginButton;
            CancelButton = _cancelButton;

            _card.Controls.Add(_brandMark);
            _card.Controls.Add(_title);
            _card.Controls.Add(_subtitle);
            _card.Controls.Add(_banner);
            _card.Controls.Add(_hostField);
            _card.Controls.Add(_userField);
            _card.Controls.Add(_passField);
            _card.Controls.Add(_rememberCheck);
            _card.Controls.Add(_actions);
            _card.Controls.Add(_footerHint);
            Controls.Add(_card);

            _hostField.SizeChanged += (_, _) => LayoutCard();
            _userField.SizeChanged += (_, _) => LayoutCard();
            _passField.SizeChanged += (_, _) => LayoutCard();
            _banner.SizeChanged += (_, _) => LayoutCard();

            Resize += (_, _) => CenterCard();
            Shown += async (_, _) =>
            {
                LayoutCard();
                CenterCard();

                if (AutoLogin && _rememberCheck.Checked)
                {
                    await TryLoginAsync(automatic: true);
                    if (Services != null)
                        return;
                }

                if (string.IsNullOrWhiteSpace(_usernameInput.Text))
                    _usernameInput.FocusInput();
                else
                    _passwordInput.FocusInput();
            };

            var saved = CredentialStore.Load();
            if (saved.HasValue)
            {
                _usernameInput.Text = saved.Value.Username;
                _passwordInput.Text = saved.Value.Password;
                _rememberCheck.Checked = true;
            }

            LayoutCard();
            CenterCard();
        }

        public ClientServices? Services { get; private set; }

        /// <summary>When true (client started with Windows), saved credentials are used automatically.</summary>
        public bool AutoLogin { get; set; }

        /// <summary>True when the current login used the saved credentials without manual input.</summary>
        public bool LoggedInAutomatically { get; private set; }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var brush = FaxTheme.CreateBrandGradient(ClientRectangle))
                g.FillRectangle(brush, ClientRectangle);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var soft = new SolidBrush(Color.FromArgb(18, 255, 255, 255));
            var size = Math.Max(ClientSize.Width, ClientSize.Height);
            g.FillEllipse(soft, ClientSize.Width - (int)(size * 0.42), -(int)(size * 0.22), (int)(size * 0.72), (int)(size * 0.72));
            g.FillEllipse(soft, -(int)(size * 0.28), ClientSize.Height - (int)(size * 0.42), (int)(size * 0.68), (int)(size * 0.68));
            g.SmoothingMode = SmoothingMode.Default;
        }

        private void LayoutCard()
        {
            if (_layingOut || _card == null)
                return;

            _layingOut = true;
            try
            {
                var contentWidth = CardWidth - CardPaddingX * 2;
                var x = CardPaddingX;
                var y = 30;

                _brandMark.SetBounds((CardWidth - _brandMark.Width) / 2, y, _brandMark.Width, _brandMark.Height);
                y += _brandMark.Height + 14;

                _title.SetBounds(x, y, contentWidth, 38);
                y += 38;

                _subtitle.SetBounds(x, y, contentWidth, 24);
                y += 24 + 18;

                if (_banner.Visible)
                {
                    _banner.SetBounds(x, y, contentWidth, Math.Max(44, _banner.Height));
                    y += _banner.Height + 12;
                }

                _hostField.SetBounds(x, y, contentWidth, _hostField.Height);
                y += _hostField.Height + 8;

                _userField.SetBounds(x, y, contentWidth, _userField.Height);
                y += _userField.Height + 8;

                _passField.SetBounds(x, y, contentWidth, _passField.Height);
                y += _passField.Height + 4;

                _rememberCheck.SetBounds(x, y, contentWidth, _rememberCheck.Height);
                y += _rememberCheck.Height + 6;

                _actions.SetBounds(x, y, contentWidth, 46);
                y += 46 + 8;

                _footerHint.SetBounds(x, y, contentWidth, 34);
                y += 34 + 24;

                var targetHeight = Math.Max(420, y);
                if (_card.Height != targetHeight || _card.Width != CardWidth)
                    _card.Size = new Size(CardWidth, targetHeight);

                CenterCard();
            }
            finally
            {
                _layingOut = false;
            }
        }

        private void CenterCard()
        {
            if (_card == null)
                return;

            _card.Location = new Point(
                Math.Max(16, (ClientSize.Width - _card.Width) / 2),
                Math.Max(16, (ClientSize.Height - _card.Height) / 2));
        }

        private async Task TryLoginAsync(bool automatic = false)
        {
            if (_loginButton.IsLoading)
                return;

            _banner.Clear();
            _usernameInput.SetError(null);
            _passwordInput.SetError(null);

            var username = _usernameInput.Text.Trim();
            var password = _passwordInput.Text;

            if (username.Length == 0)
            {
                _usernameInput.SetError("اسم مستخدم الفرع مطلوب.");
                _usernameInput.FocusInput();
                return;
            }
            if (password.Length == 0)
            {
                _passwordInput.SetError("كلمة المرور مطلوبة.");
                _passwordInput.FocusInput();
                return;
            }

            _config.ApplyHostInput(_hostInput.Text);

            _loginButton.IsLoading = true;
            _cancelButton.Enabled = false;
            FaxTrackerApiClient? api = null;
            try
            {
                api = new FaxTrackerApiClient(_config.BuildBaseUrl());
                var result = await api.LoginAsync(username, password);

                if (result.SchemaVersion != Migrator.SchemaVersion)
                {
                    await api.LogoutAsync();
                    api.Dispose();
                    api = null;
                    _banner.ShowMessage(
                        UiBannerKind.Danger,
                        $"إصدار قاعدة البيانات ({result.SchemaVersion}) غير متوافق مع إصدار البرنامج ({Migrator.SchemaVersion}). يرجى تحديث البرنامج.");
                    LayoutCard();
                    return;
                }

                if (!string.Equals(result.Role, UserRoles.Branch, StringComparison.OrdinalIgnoreCase) ||
                    result.Branch == null ||
                    !result.Branch.IsActive)
                {
                    await api.LogoutAsync();
                    api.Dispose();
                    api = null;
                    _banner.ShowMessage(UiBannerKind.Danger, "الحساب معطل أو غير مصرح له كحساب فرع. راجع مكتب المتابعة.");
                    LayoutCard();
                    return;
                }

                _config.Save();
                try
                {
                    if (_rememberCheck.Checked)
                        CredentialStore.Save(username, password);
                    else
                        CredentialStore.Clear();
                }
                catch (Exception rememberEx)
                {
                    // Remembering credentials is optional; never block a valid login.
                    AsyncRunner.LogException(rememberEx);
                }

                Services = new ClientServices(api, result.Branch);
                api = null; // Ownership transferred to ClientServices.
                LoggedInAutomatically = automatic;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                api?.Dispose();
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
                LayoutCard();
            }
            finally
            {
                if (!IsDisposed)
                {
                    _loginButton.IsLoading = false;
                    _cancelButton.Enabled = true;
                }
            }
        }
    }
}

