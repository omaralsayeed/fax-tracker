using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;
using MySqlConnector;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class LoginForm : FaxForm
    {
        private const int CardWidth = 468;
        private const int CardPaddingX = 34;

        private readonly UiInput _hostInput;
        private readonly UiInput _databaseInput;
        private readonly UiInput _passwordInput;
        private readonly UiBanner _banner;
        private readonly UiButton _loginButton;
        private readonly UiButton _skipButton;
        private readonly UiButton _cancelButton;
        private readonly UiCard _card;
        private readonly ServerConnectionSettings _config;

        private readonly UiBrandMark _brandMark;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly UiField _hostField;
        private readonly UiField _databaseField;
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

            _hostInput = new UiInput { Text = _config.Host, AccessibleName = "عنوان الخادم" };
            _hostField = new UiField("عنوان الخادم", _hostInput);

            _databaseInput = new UiInput { Text = _config.Database, AccessibleName = "قاعدة البيانات" };
            _databaseField = new UiField("قاعدة البيانات", _databaseInput);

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
            _passwordField = new UiField("كلمة مرور المسؤول (admin)", _passwordInput);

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

            _skipButton = new UiButton
            {
                Text = "تخطي (اختبار)",
                LoadingText = "جارٍ التحضير...",
                Variant = UiButtonVariant.Ghost,
                Width = 126,
                Margin = new Padding(0, 0, 4, 0)
            };
            _skipButton.Click += async (_, _) => await SkipLoginForTestingAsync();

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
            _actions.Controls.Add(_skipButton);
            _actions.Controls.Add(_cancelButton);

            _footerHint = new Label
            {
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                Text = "يتصل هذا التطبيق بقاعدة بيانات MariaDB المحلية أو على الشبكة.",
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
            _card.Controls.Add(_databaseField);
            _card.Controls.Add(_passwordField);
            _card.Controls.Add(_actions);
            _card.Controls.Add(_footerHint);
            Controls.Add(_card);

            _hostField.SizeChanged += (_, _) => LayoutCard();
            _databaseField.SizeChanged += (_, _) => LayoutCard();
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

                _databaseField.SetBounds(x, y, contentWidth, _databaseField.Height);
                y += _databaseField.Height + 8;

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
            _passwordInput.SetError(null);

            var password = _passwordInput.Text;
            if (string.IsNullOrEmpty(password))
            {
                _passwordInput.SetError("كلمة المرور مطلوبة.");
                _passwordInput.FocusInput();
                LayoutCard();
                return;
            }

            _config.Host = string.IsNullOrWhiteSpace(_hostInput.Text) ? "127.0.0.1" : _hostInput.Text.Trim();
            _config.Database = string.IsNullOrWhiteSpace(_databaseInput.Text) ? "fax_tracker" : _databaseInput.Text.Trim();

            _loginButton.IsLoading = true;
            _skipButton.Enabled = false;
            _cancelButton.Enabled = false;

            try
            {
                var connStr = _config.BuildConnectionString("admin", password);
                var db = new Db(connStr);

                var version = await Migrator.GetSchemaVersionAsync(db);
                if (version != Migrator.SchemaVersion)
                {
                    _banner.ShowMessage(
                        UiBannerKind.Danger,
                        $"إصدار قاعدة البيانات ({version}) غير متوافق مع إصدار البرنامج ({Migrator.SchemaVersion}).");
                    LayoutCard();
                    return;
                }

                var services = new ServerServices(db, "admin");
                await services.Soldiers.DischargeDueAsync();

                using (var conn = await db.OpenAsync())
                using (var tx = await conn.BeginTransactionAsync())
                {
                    await services.Audit.WriteAsync(tx, AuditAction.Login, "session", null, new { role = "admin" });
                    await tx.CommitAsync();
                }

                _config.Save();
                AuthenticatedServices = services;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (MySqlException ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
                LayoutCard();
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
                LayoutCard();
            }
            finally
            {
                if (!IsDisposed)
                {
                    _loginButton.IsLoading = false;
                    _skipButton.Enabled = true;
                    _cancelButton.Enabled = true;
                }
            }
        }

        private async Task SkipLoginForTestingAsync()
        {
            _banner.Clear();
            _loginButton.Enabled = false;
            _skipButton.IsLoading = true;
            _cancelButton.Enabled = false;

            try
            {
                var dbName = string.IsNullOrWhiteSpace(_databaseInput.Text) ? "fax_tracker" : _databaseInput.Text.Trim();
                var envConn = Environment.GetEnvironmentVariable("FAX_TRACKER_TEST_DB")
                              ?? Environment.GetEnvironmentVariable("FAX_TRACKER_TEST_DB", EnvironmentVariableTarget.User);

                string connStr;
                if (!string.IsNullOrWhiteSpace(envConn))
                {
                    var builder = new MySqlConnectionStringBuilder(envConn)
                    {
                        Database = string.Empty,
                        CharacterSet = "utf8mb4"
                    };
                    using (var rootConn = new MySqlConnection(builder.ConnectionString))
                    {
                        await rootConn.OpenAsync();
                        using var cmd = rootConn.CreateCommand();
                        cmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{dbName.Replace("`", "``")}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
                        await cmd.ExecuteNonQueryAsync();
                    }

                    builder.Database = dbName;
                    connStr = builder.ConnectionString;
                }
                else
                {
                    _config.Host = string.IsNullOrWhiteSpace(_hostInput.Text) ? "127.0.0.1" : _hostInput.Text.Trim();
                    _config.Database = dbName;
                    connStr = _config.BuildConnectionString("admin", string.Empty);
                }

                var db = new Db(connStr);
                var scriptFolder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "db"));
                if (!Directory.Exists(scriptFolder))
                    scriptFolder = Path.Combine(AppContext.BaseDirectory, "db");

                if (Directory.Exists(scriptFolder) && await Migrator.GetSchemaVersionAsync(db) == 0)
                    await Migrator.ApplyAsync(db, scriptFolder);

                AuthenticatedServices = new ServerServices(db, "admin (test)");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
                LayoutCard();
            }
            finally
            {
                if (!IsDisposed)
                {
                    _loginButton.Enabled = true;
                    _skipButton.IsLoading = false;
                    _cancelButton.Enabled = true;
                }
            }
        }
    }
}
