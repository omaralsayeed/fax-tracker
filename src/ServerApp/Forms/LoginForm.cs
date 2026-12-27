using System;
using System.Drawing;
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
        private readonly UiInput _hostInput;
        private readonly UiInput _databaseInput;
        private readonly UiInput _passwordInput;
        private readonly UiBanner _banner;
        private readonly UiButton _loginButton;
        private readonly UiButton _skipButton;
        private readonly UiButton _cancelButton;
        private readonly UiCard _card;
        private readonly ServerConnectionSettings _config;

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
                Size = new Size(440, 480),
                Padding = new Padding(FaxTheme.Space6)
            };

            var title = new Label
            {
                Dock = DockStyle.Top,
                Height = 40,
                Font = FaxTheme.HeadingLg,
                ForeColor = FaxTheme.Foreground,
                Text = "نظام متابعة الفاكسات",
                TextAlign = ContentAlignment.MiddleCenter
            };

            var subtitle = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                Text = "نسخة المكتب الرئيسي (admin)",
                TextAlign = ContentAlignment.MiddleCenter
            };

            _banner = new UiBanner { Dock = DockStyle.Top, Margin = new Padding(0, 8, 0, 8) };

            var hostLabel = CreateFieldLabel("عنوان الخادم");
            _hostInput = new UiInput { Dock = DockStyle.Top, Text = _config.Host, AccessibleName = "عنوان الخادم" };

            var dbLabel = CreateFieldLabel("قاعدة البيانات");
            _databaseInput = new UiInput { Dock = DockStyle.Top, Text = _config.Database, AccessibleName = "قاعدة البيانات" };

            var passLabel = CreateFieldLabel("كلمة مرور المسؤول (admin)");
            _passwordInput = new UiInput
            {
                Dock = DockStyle.Top,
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

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Color.Transparent,
                Padding = new Padding(0, FaxTheme.Space2, 0, 0)
            };

            _loginButton = new UiButton
            {
                Text = "دخول",
                LoadingText = "جارٍ التحقق...",
                Variant = UiButtonVariant.Primary,
                Width = 140
            };
            _loginButton.Click += async (_, _) => await TryLoginAsync();

            _cancelButton = new UiButton
            {
                Text = "إغلاق",
                Variant = UiButtonVariant.Outline,
                DialogResult = DialogResult.Cancel,
                Width = 100
            };
            _cancelButton.Click += (_, _) => Close();

            _skipButton = new UiButton
            {
                Text = "تخطي (اختبار)",
                LoadingText = "جارٍ التحضير...",
                Variant = UiButtonVariant.Ghost,
                Width = 130
            };
            _skipButton.Click += async (_, _) => await SkipLoginForTestingAsync();

            actions.Controls.Add(_loginButton);
            actions.Controls.Add(_skipButton);
            actions.Controls.Add(_cancelButton);

            AcceptButton = _loginButton;
            CancelButton = _cancelButton;

            // Add in reverse Dock.Top order.
            _card.Controls.Add(actions);
            _card.Controls.Add(_passwordInput);
            _card.Controls.Add(passLabel);
            _card.Controls.Add(_databaseInput);
            _card.Controls.Add(dbLabel);
            _card.Controls.Add(_hostInput);
            _card.Controls.Add(hostLabel);
            _card.Controls.Add(_banner);
            _card.Controls.Add(subtitle);
            _card.Controls.Add(title);

            Controls.Add(_card);
            Resize += (_, _) => CenterCard();
            Shown += (_, _) =>
            {
                CenterCard();
                _passwordInput.FocusInput();
            };
        }

        public ServerServices? AuthenticatedServices { get; private set; }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using var brush = FaxTheme.CreateBrandGradient(ClientRectangle);
            e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        private void CenterCard()
        {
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
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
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

        private static Label CreateFieldLabel(string text) => new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            Font = FaxTheme.CaptionBold,
            ForeColor = FaxTheme.MutedForeground,
            Text = text,
            TextAlign = ContentAlignment.BottomLeft,
            Padding = new Padding(0, 6, 0, 2)
        };
    }
}
