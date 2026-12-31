using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Contracts;
using FaxTracker.Core.Api;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class LoginForm : FaxForm
    {
        private const int CardWidth = 468;
        private const int CardPaddingX = 34;

        private readonly UiInput _hostInput;
        private readonly UiInput _usernameInput;
        private readonly UiInput _passwordInput;
        private readonly UiBanner _banner;
        private readonly UiButton _loginButton;
        private readonly UiButton _cancelButton;
        private readonly UiCard _card;
        private readonly ServerConnectionSettings _config;

        private readonly UiBrandMark _brandMark;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly UiField _hostField;
        private readonly UiField _userField;
        private readonly UiField _passwordField;
        private readonly Panel _actions;
        private readonly Label _footerHint;
        private bool _layingOut;

        public LoginForm()
        {
            Text = "تسجيل الدخول — مكتب المتابعة";
            MinimumSize = new Size(FaxTheme.MinWindowWidth, FaxTheme.MinWindowHeight);
            ClientSize = new Size(1060, 740);
            StartPosition = FormStartPosition.CenterScreen;
            Padding = new Padding(0);

            _config = ServerConnectionSettings.Load();

            _card = new UiCard
            {
                Size = new Size(CardWidth, 500),
                Padding = new Padding(0)
            };

            _brandMark = new UiBrandMark { Size = new Size(56, 56) };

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
                Text = "نسخة المكتب الرئيسي — الدخول بحساب المسؤول",
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            _banner = new UiBanner { Dock = DockStyle.None };

            _hostInput = new UiInput { Text = _config.DisplayHost, AccessibleName = "عنوان خادم API" };
            _hostField = new UiField("عنوان الخادم (IP أو IP:منفذ)", _hostInput);

            _usernameInput = new UiInput { Text = "admin", AccessibleName = "اسم المستخدم" };
            _userField = new UiField("اسم المستخدم", _usernameInput);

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
            _passwordField = new UiField("كلمة مرور المسؤول", _passwordInput);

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
                Width = 120,
                Margin = new Padding(0, 0, 8, 0)
            };
            _loginButton.Click += async (_, _) => await TryLoginAsync();

            _cancelButton = new UiButton
            {
                Text = "إغلاق",
                Variant = UiButtonVariant.Outline,
                DialogResult = DialogResult.Cancel,
                Width = 96,
                Margin = new Padding(0)
            };
            _cancelButton.Click += (_, _) => Close();

            _actions.Controls.Add(_loginButton);
            _actions.Controls.Add(_cancelButton);

            _footerHint = new Label
            {
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                Text = "يتصل هذا التطبيق بخدمة FaxTracker API عبر الشبكة المحلية.",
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
            _card.Controls.Add(_passwordField);
            _card.Controls.Add(_actions);
            _card.Controls.Add(_footerHint);
            Controls.Add(_card);

            _hostField.SizeChanged += (_, _) => LayoutCard();
            _userField.SizeChanged += (_, _) => LayoutCard();
            _passwordField.SizeChanged += (_, _) => LayoutCard();
            _banner.SizeChanged += (_, _) => LayoutCard();

            Resize += (_, _) => CenterCard();
            Shown += (_, _) =>
            {
                LayoutCard();
                CenterCard();
                _passwordInput.FocusInput();
            };

            LayoutCard();
            CenterCard();
        }

        public ServerServices? AuthenticatedServices { get; private set; }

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

                _passwordField.SetBounds(x, y, contentWidth, _passwordField.Height);
                y += _passwordField.Height + 6;

                _actions.SetBounds(x, y, contentWidth, 46);
                y += 46 + 8;

                _footerHint.SetBounds(x, y, contentWidth, 34);
                y += 34 + 24;

                var targetHeight = Math.Max(400, y);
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

        private async Task TryLoginAsync()
        {
            _banner.Clear();
            _usernameInput.SetError(null);
            _passwordInput.SetError(null);

            var username = _usernameInput.Text.Trim();
            var password = _passwordInput.Text;
            if (username.Length == 0)
            {
                _usernameInput.SetError("اسم المستخدم مطلوب.");
                _usernameInput.FocusInput();
                LayoutCard();
                return;
            }
            if (string.IsNullOrEmpty(password))
            {
                _passwordInput.SetError("كلمة المرور مطلوبة.");
                _passwordInput.FocusInput();
                LayoutCard();
                return;
            }

            _config.ApplyHostInput(_hostInput.Text);

            _loginButton.IsLoading = true;
            _cancelButton.Enabled = false;

            FaxTrackerApiClient? api = null;
            try
            {
                api = new FaxTrackerApiClient(_config.BuildBaseUrl());
                var login = await api.LoginAsync(username, password);

                if (!string.Equals(login.Role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
                {
                    await api.LogoutAsync();
                    api.Dispose();
                    api = null;
                    _banner.ShowMessage(UiBannerKind.Danger, "هذا الحساب مخصص لنسخة الفرع وليس للمكتب الرئيسي.");
                    LayoutCard();
                    return;
                }

                var services = new ServerServices(api, login.Username);
                api = null; // Ownership transferred to ServerServices.

                try
                {
                    await services.Soldiers.DischargeDueAsync();
                }
                catch (Exception dischargeEx)
                {
                    AsyncRunner.LogException(dischargeEx);
                }

                _config.Save();
                AuthenticatedServices = services;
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
