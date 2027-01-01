using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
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
        private const int CardWidth = 460;
        private const int CardPaddingX = 42;
        private const string BackgroundResourceName = "FaxTracker.ClientApp.Assets.login-background.jpg";
        private const int BackgroundMaxWidth = 1920;

        private static readonly Lazy<Image?> LoginBackgroundImage = new Lazy<Image?>(LoadLoginBackgroundImage);

        private readonly UiInput _usernameInput;
        private readonly UiInput _passwordInput;
        private readonly UiCheckBox _rememberCheck;
        private readonly UiBanner _banner;
        private readonly UiButton _loginButton;
        private readonly UiButton _cancelButton;
        private readonly UiButton _settingsButton;
        private readonly ToolTip _settingsTip;
        private readonly UiGlassCard _card;
        private readonly ClientConnectionSettings _config;

        private readonly UiBrandMark _brandMark;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly UiField _userField;
        private readonly UiField _passField;
        private readonly Panel _actions;
        private readonly Label _footerHint;
        private readonly Label _serverLabel;
        private bool _layingOut;

        public LoginForm()
        {
            Text = "تسجيل الدخول — نسخة الفرع";
            MinimumSize = new Size(FaxTheme.MinWindowWidth, FaxTheme.MinWindowHeight);
            ClientSize = new Size(1060, 760);
            StartPosition = FormStartPosition.CenterScreen;
            Padding = new Padding(0);
            AutoScroll = true;

            _config = ClientConnectionSettings.Load();

            _card = new UiGlassCard
            {
                Size = new Size(CardWidth, 540),
                Padding = new Padding(0),
                CornerRadius = 28,
                BackdropRenderer = PaintCardBackdrop
            };

            _brandMark = new UiBrandMark
            {
                Size = new Size(64, 64)
            };

            _title = new Label
            {
                Font = FaxTheme.HeadingLg,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = "نظام متابعة الفاكسات",
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            _subtitle = new Label
            {
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = "نسخة الفرع — الدخول بحساب الفرع",
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            _banner = new UiBanner { Dock = DockStyle.None };

            _usernameInput = new UiInput
            {
                AccessibleName = "اسم المستخدم",
                MaxLength = 128,
                BackColor = Color.Transparent
            };
            _userField = new UiField("اسم المستخدم", _usernameInput);

            _passwordInput = new UiInput
            {
                UseSystemPasswordChar = true,
                AccessibleName = "كلمة المرور",
                BackColor = Color.Transparent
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
                Height = 28,
                BackColor = Color.Transparent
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
                Width = 150,
                Margin = new Padding(0, 0, 8, 0)
            };
            _loginButton.Click += async (_, _) => await TryLoginAsync();

            _cancelButton = new UiButton
            {
                Text = "إغلاق",
                Variant = UiButtonVariant.Outline,
                DialogResult = DialogResult.Cancel,
                Width = 110,
                Margin = new Padding(0)
            };
            _cancelButton.Click += (_, _) => Close();

            _actions.Controls.Add(_loginButton);
            _actions.Controls.Add(_cancelButton);

            _footerHint = new Label
            {
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = "تُحفظ بيانات الدخول مشفّرة على هذا الجهاز عند اختيار «تذكر» فقط.",
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            _serverLabel = new Label
            {
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            // Settings button: icon only, at the top-left corner of the login window.
            _settingsButton = new UiButton
            {
                IconGlyph = UiIcons.Gear,
                Size = new Size(44, 44),
                Variant = UiButtonVariant.IconPlain,
                BackColor = Color.Transparent,
                AccessibleName = "إعدادات الاتصال",
                TabStop = true
            };
            _settingsButton.Click += (_, _) => OpenConnectionSettings();
            _settingsTip = new ToolTip();
            _settingsTip.SetToolTip(_settingsButton, "إعدادات الاتصال (IP)");

            AcceptButton = _loginButton;
            CancelButton = _cancelButton;

            _card.Controls.Add(_brandMark);
            _card.Controls.Add(_title);
            _card.Controls.Add(_subtitle);
            _card.Controls.Add(_banner);
            _card.Controls.Add(_userField);
            _card.Controls.Add(_passField);
            _card.Controls.Add(_rememberCheck);
            _card.Controls.Add(_actions);
            _card.Controls.Add(_footerHint);
            _card.Controls.Add(_serverLabel);
            Controls.Add(_settingsButton);
            Controls.Add(_card);

            _userField.SizeChanged += (_, _) => LayoutCard();
            _passField.SizeChanged += (_, _) => LayoutCard();
            _actions.SizeChanged += (_, _) => LayoutCard();
            _banner.SizeChanged += (_, _) => LayoutCard();

            Resize += (_, _) => CenterCard();
            Shown += async (_, _) =>
            {
                UpdateServerLabel();
                LayoutCard();
                CenterCard();

                if (AutoLogin && _rememberCheck.Checked)
                {
                    await TryLoginAsync(automatic: true);
                    if (Services != null)
                        return;
                }

                _usernameInput.FocusInput();
            };

            var saved = CredentialStore.Load();
            if (saved.HasValue)
            {
                _usernameInput.Text = saved.Value.Username;
                _passwordInput.Text = saved.Value.Password;
                _rememberCheck.Checked = true;
            }

            UpdateServerLabel();
            LayoutCard();
            CenterCard();
        }

        public ClientServices? Services { get; private set; }

        /// <summary>When true (client started with Windows), saved credentials are used automatically.</summary>
        public bool AutoLogin { get; set; }

        /// <summary>True when the current login used the saved credentials without manual input.</summary>
        public bool LoggedInAutomatically { get; private set; }

        private void UpdateServerLabel()
        {
            _serverLabel.Text = $"عنوان الخادم الحالي: {_config.DisplayHost}";
        }

        private void OpenConnectionSettings()
        {
            using var dialog = new ConnectionSettingsDialog(_config.DisplayHost);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            _config.ApplyHostInput(dialog.HostText);
            _config.Save();
            UpdateServerLabel();
            _banner.Clear();
            LayoutCard();
        }

        private static Image? LoadLoginBackgroundImage()
        {
            try
            {
                using var stream = typeof(LoginForm).Assembly.GetManifestResourceStream(BackgroundResourceName);
                if (stream != null)
                {
                    using var source = Image.FromStream(stream);
                    return Downscale(source);
                }
            }
            catch
            {
                // Fall through to the file-based background.
            }

            try
            {
                var path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FaxTracker",
                    "login-background.jpg");
                if (File.Exists(path))
                {
                    using var source = Image.FromFile(path);
                    return Downscale(source);
                }
            }
            catch
            {
                // No background available; the theme gradient is used instead.
            }

            return null;
        }

        private static Image Downscale(Image source)
        {
            if (source.Width <= BackgroundMaxWidth)
                return new Bitmap(source);

            var ratio = (double)BackgroundMaxWidth / source.Width;
            var width = BackgroundMaxWidth;
            var height = Math.Max(1, (int)Math.Round(source.Height * ratio));
            var result = new Bitmap(width, height);
            using (var g = Graphics.FromImage(result))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.DrawImage(source, 0, 0, width, height);
            }
            return result;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            var rect = ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0)
                return;

            var background = LoginBackgroundImage.Value;
            if (background != null)
            {
                // Cover the whole window with the picture, keeping its aspect ratio.
                // The RTL form mirrors the drawing, so the picture shows mirrored.
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var scale = Math.Max((double)rect.Width / background.Width, (double)rect.Height / background.Height);
                var width = Math.Max(rect.Width, (int)Math.Ceiling(background.Width * scale));
                var height = Math.Max(rect.Height, (int)Math.Ceiling(background.Height * scale));
                g.DrawImage(background, (rect.Width - width) / 2, (rect.Height - height) / 2, width, height);

                // Soft dark layer so the login card stays readable over the picture.
                using var scrim = new SolidBrush(Color.FromArgb(96, 24, 16, 10));
                g.FillRectangle(scrim, rect);
                return;
            }

            using var brush = FaxTheme.CreateBrandGradient(rect);
            g.FillRectangle(brush, rect);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var soft = new SolidBrush(Color.FromArgb(18, 255, 255, 255));
            var size = Math.Max(ClientSize.Width, ClientSize.Height);
            g.FillEllipse(soft, ClientSize.Width - (int)(size * 0.42), -(int)(size * 0.22), (int)(size * 0.72), (int)(size * 0.72));
            g.FillEllipse(soft, -(int)(size * 0.28), ClientSize.Height - (int)(size * 0.42), (int)(size * 0.68), (int)(size * 0.68));
            g.SmoothingMode = SmoothingMode.Default;
        }

        /// <summary>
        /// Paints the part of the window backdrop that sits behind the card. The card is a normal
        /// (non-mirrored) child window, so the picture is flipped here to line up with the mirrored
        /// background painted by the form.
        /// </summary>
        private void PaintCardBackdrop(Graphics g, Rectangle cardBoundsOnForm)
        {
            var rect = ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0)
                return;

            var state = g.Save();
            g.TranslateTransform(-cardBoundsOnForm.X, -cardBoundsOnForm.Y);

            var background = LoginBackgroundImage.Value;
            if (background != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var scale = Math.Max((double)rect.Width / background.Width, (double)rect.Height / background.Height);
                var width = Math.Max(rect.Width, (int)Math.Ceiling(background.Width * scale));
                var height = Math.Max(rect.Height, (int)Math.Ceiling(background.Height * scale));
                g.DrawImage(background, (rect.Width - width) / 2, (rect.Height - height) / 2, width, height);
            }
            else
            {
                using var brush = FaxTheme.CreateBrandGradient(rect);
                g.FillRectangle(brush, rect);
            }

            using (var scrim = new SolidBrush(Color.FromArgb(96, 24, 16, 10)))
                g.FillRectangle(scrim, rect);

            g.Restore(state);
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
                var y = 34;

                _brandMark.SetBounds((CardWidth - _brandMark.Width) / 2, y, _brandMark.Width, _brandMark.Height);
                y += _brandMark.Height + 14;

                _title.SetBounds(x, y, contentWidth, 40);
                y += 40;

                _subtitle.SetBounds(x, y, contentWidth, 24);
                y += 24 + 22;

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

                _userField.SetBounds(x, y, contentWidth, _userField.Height);
                y += _userField.Height + 8;

                _passField.SetBounds(x, y, contentWidth, _passField.Height);
                y += _passField.Height + 4;

                _rememberCheck.SetBounds(x, y, contentWidth, _rememberCheck.Height);
                y += _rememberCheck.Height + 10;

                _actions.SetBounds(x, y, contentWidth, 46);
                y += 46 + 8;

                _footerHint.SetBounds(x, y, contentWidth, 34);
                y += 34;

                _serverLabel.SetBounds(x, y, contentWidth, 20);
                y += 20 + 30;

                var targetHeight = Math.Max(440, y);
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

            var margin = Math.Max(28, Math.Min(110, ClientSize.Width / 14));
            AutoScrollMinSize = new Size(CardWidth + margin + 32, _card.Height + 32);

            // The form is mirrored (RTL layout): a small X value places the card on the visual right side.
            _card.Location = new Point(
                margin,
                Math.Max(16, (ClientSize.Height - _card.Height) / 2));

            // The form is mirrored (RTL layout), so a large X value places the button on the visual left side.
            _settingsButton.Location = new Point(
                Math.Max(16, ClientSize.Width - _settingsButton.Width - 16),
                16);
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
                _usernameInput.SetError("اسم الفرع أو اسم المستخدم مطلوب.");
                _usernameInput.FocusInput();
                LayoutCard();
                return;
            }
            if (password.Length == 0)
            {
                _passwordInput.SetError("كلمة المرور مطلوبة.");
                _passwordInput.FocusInput();
                LayoutCard();
                return;
            }

            _loginButton.IsLoading = true;
            _cancelButton.Enabled = false;
            _settingsButton.Enabled = false;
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
                    _settingsButton.Enabled = true;
                }
            }
        }
    }
}
