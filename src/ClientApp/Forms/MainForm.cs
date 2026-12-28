using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ClientApp.Forms
{
    internal sealed class MainForm : FaxForm
    {
        private readonly ClientServices _services;
        private readonly UiNavRail _navRail;
        private readonly Panel _contentHost;
        private readonly UiBadge _statusBadge;
        private readonly PictureBox _logoBox;
        private readonly UiBrandMark _brandMark;
        private readonly UiBanner _banner;
        private readonly System.Windows.Forms.Timer _retryTimer;
        private readonly System.Windows.Forms.Timer _bannerHideTimer;
        private readonly Notifier _notifier;
        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ToolStripMenuItem _startupItem;
        private readonly Icon _trayIconImage;
        private readonly bool _startHidden;

        private ClientFaxListView? _activeFaxes;
        private ClientPresentationsView? _presentations;
        private string _activeKey = "faxes";
        private bool _pingInProgress;
        private bool _allowExit;
        private bool _trayHintShown;

        public MainForm(ClientServices services, bool startHidden = false)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _startHidden = startHidden;

            Text = $"نظام متابعة الفاكسات — {services.Branch.Name}";
            MinimumSize = new Size(FaxTheme.MinWindowWidth, FaxTheme.MinWindowHeight);
            ClientSize = new Size(1366, 768);
            StartPosition = FormStartPosition.CenterScreen;
            Padding = new Padding(0);

            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = FaxTheme.Surface
            };
            topBar.Paint += (_, e) =>
            {
                using var pen = new Pen(FaxTheme.Border, 1f);
                e.Graphics.DrawLine(pen, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };

            _brandMark = new UiBrandMark { Size = new Size(38, 38) };
            _logoBox = new PictureBox
            {
                Size = new Size(38, 38),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Visible = false
            };

            var titleLabel = new Label
            {
                AutoSize = false,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = "نظام متابعة الفاكسات",
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };

            var subtitleLabel = new Label
            {
                AutoSize = false,
                Font = FaxTheme.Caption,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = $"نسخة الفرع  •  {services.Branch.Name}",
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };

            _statusBadge = new UiBadge
            {
                Status = SemanticStatus.Connected,
                Text = "متصل",
                Height = 32,
                AccessibleName = "حالة الاتصال بالخادم"
            };

            topBar.Controls.Add(_statusBadge);
            topBar.Controls.Add(subtitleLabel);
            topBar.Controls.Add(titleLabel);
            topBar.Controls.Add(_logoBox);
            topBar.Controls.Add(_brandMark);

            topBar.Resize += (_, _) =>
            {
                var right = topBar.ClientSize.Width - FaxTheme.Space4;
                var isRtlRight = RightToLeft == RightToLeft.Yes;
                // In RTL layouts the "start" side is the right edge.
                if (isRtlRight)
                {
                    _statusBadge.Location = new Point(FaxTheme.Space4, (topBar.Height - _statusBadge.Height) / 2);

                    Control brandVisual = _logoBox.Visible ? (Control)_logoBox : _brandMark;
                    brandVisual.Location = new Point(right - brandVisual.Width, (topBar.Height - brandVisual.Height) / 2);

                    var textRight = brandVisual.Left - 12;
                    var textLeft = Math.Max(_statusBadge.Right + 16, textRight - 560);
                    var textWidth = Math.Max(80, textRight - textLeft);
                    titleLabel.SetBounds(textLeft, 12, textWidth, 24);
                    subtitleLabel.SetBounds(textLeft, 34, textWidth, 18);
                }
                else
                {
                    _statusBadge.Location = new Point(topBar.ClientSize.Width - _statusBadge.Width - FaxTheme.Space4, (topBar.Height - _statusBadge.Height) / 2);
                    _brandMark.Location = new Point(FaxTheme.Space4, (topBar.Height - _brandMark.Height) / 2);
                    _logoBox.Location = _brandMark.Location;
                    var textLeft = FaxTheme.Space4 + _brandMark.Width + 12;
                    var textWidth = Math.Max(120, topBar.ClientSize.Width - textLeft - _statusBadge.Width - 40);
                    titleLabel.SetBounds(textLeft, 12, textWidth, 24);
                    subtitleLabel.SetBounds(textLeft, 34, textWidth, 18);
                }
            };
            _statusBadge.SizeChanged += (_, _) => topBar.PerformLayout();

            _navRail = new UiNavRail();
            _navRail.SetItems(new[]
            {
                new UiNavItem("faxes", "الفاكسات", "\uE749"),
                new UiNavItem("presentations", "العروض الشخصية", "\uE823")
            }, "faxes");
            _navRail.SelectedChanged += async (_, key) => await NavigateAsync(key);

            _banner = new UiBanner { Dock = DockStyle.Top };
            _contentHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = FaxTheme.Background,
                Padding = new Padding(FaxTheme.Space4)
            };

            var body = new Panel { Dock = DockStyle.Fill, BackColor = FaxTheme.Background };
            body.Controls.Add(_contentHost);
            body.Controls.Add(_banner);

            Controls.Add(body);
            Controls.Add(_navRail);
            Controls.Add(topBar);

            _retryTimer = new System.Windows.Forms.Timer { Interval = 10000 };
            _retryTimer.Tick += async (_, _) => await RetryPingAsync();

            _bannerHideTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            _bannerHideTimer.Tick += (_, _) =>
            {
                _bannerHideTimer.Stop();
                if (_services.ConnectionState == ConnectionState.Online)
                    _banner.Clear();
            };

            _services.ConnectionStateChanged += OnConnectionStateChanged;
            _services.ManualRefreshRequested += OnManualRefreshRequested;

            _notifier = new Notifier(_services.Gateway, _services.Branch.Id);
            _notifier.NewFaxes += OnNewFaxes;
            _notifier.Error += OnNotifierError;

            _startupItem = new ToolStripMenuItem("بدء التشغيل مع ويندوز")
            {
                Checked = StartupRegistration.IsEnabled(),
                CheckOnClick = true,
                ForeColor = FaxTheme.Foreground,
                BackColor = FaxTheme.Surface,
                Font = FaxTheme.Body
            };
            _startupItem.Click += OnStartupItemClicked;

            _trayMenu = new ContextMenuStrip
            {
                RightToLeft = RightToLeft.Yes,
                Font = FaxTheme.Body,
                BackColor = FaxTheme.Surface,
                ForeColor = FaxTheme.Foreground,
                ShowImageMargin = false,
                Renderer = new FaxTrayRenderer()
            };

            var openItem = CreateTrayItem("فتح النظام");
            openItem.Font = FaxTheme.BodyBold;
            openItem.Click += (_, _) => RestoreFromTray();

            var refreshItem = CreateTrayItem("تحديث الآن");
            refreshItem.Click += (_, _) => _services.RaiseManualRefresh();

            var exitItem = CreateTrayItem("خروج");
            exitItem.Click += (_, _) => ExitApplication();

            _trayMenu.Items.Add(openItem);
            _trayMenu.Items.Add(refreshItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_startupItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(exitItem);

            _trayIconImage = LoadTrayIcon();
            var trayText = $"متابعة الفاكسات — {services.Branch.Name}";
            if (trayText.Length > 63)
                trayText = trayText.Substring(0, 60) + "...";

            _trayIcon = new NotifyIcon
            {
                Icon = _trayIconImage,
                Text = trayText,
                Visible = true,
                ContextMenuStrip = _trayMenu
            };
            _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

            Shown += async (_, _) =>
            {
                if (_startHidden)
                    Hide();

                await LoadLogoAsync();
                await NavigateAsync("faxes");

                await CheckNotificationsAsync();
                _notifier.Start();
            };
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();

                if (!_trayHintShown)
                {
                    _trayHintShown = true;
                    UiToast.ShowInteractive(
                        null,
                        "التطبيق يعمل في شريط النظام",
                        "سيستمر وصول إشعارات الفاكسات الجديدة. اضغط مزدوجاً على الأيقونة لفتح النافذة.",
                        SemanticStatus.Neutral,
                        null,
                        4500,
                        playSound: false);
                }

                return;
            }

            base.OnFormClosing(e);
        }

        private ToolStripMenuItem CreateTrayItem(string text) => new ToolStripMenuItem(text)
        {
            ForeColor = FaxTheme.Foreground,
            BackColor = FaxTheme.Surface,
            Font = FaxTheme.Body
        };

        private Icon LoadTrayIcon()
        {
            try
            {
                var extracted = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (extracted != null)
                    return extracted;
            }
            catch
            {
                // Fall back to the system application icon.
            }

            return SystemIcons.Application;
        }

        private void RestoreFromTray()
        {
            if (IsDisposed)
                return;

            if (!Visible)
                Show();
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void ExitApplication()
        {
            _allowExit = true;
            if (_trayIcon != null)
                _trayIcon.Visible = false;
            Close();
        }

        private void OnStartupItemClicked(object? sender, EventArgs e)
        {
            var wantEnabled = _startupItem.Checked;
            if (!StartupRegistration.SetEnabled(wantEnabled))
            {
                _startupItem.Checked = !wantEnabled;
                UiDialog.ShowError(
                    this,
                    "تعذر تعديل بدء التشغيل",
                    "لم نتمكن من تحديث إعدادات بدء التشغيل مع ويندوز. تحقق من صلاحيات المستخدم.");
                return;
            }

            UiToast.ShowToast(
                this,
                wantEnabled ? "سيبدأ التطبيق تلقائياً مع ويندوز." : "تم إلغاء بدء التشغيل التلقائي.",
                SemanticStatus.Delivered);
        }

        private void OnManualRefreshRequested()
        {
            if (IsDisposed)
                return;

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(OnManualRefreshRequested));
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }

            _ = RefreshActiveAsync();
        }

        private async Task CheckNotificationsAsync()
        {
            try
            {
                await _notifier.CheckAsync();
            }
            catch (Exception ex)
            {
                OnNotifierError(ex);
            }
        }

        private void OnNotifierError(Exception ex)
        {
            if (IsDisposed)
                return;

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<Exception>(OnNotifierError), ex);
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }

            if (ClientErrors.IsConnectivity(ex))
            {
                _services.NotifyFailure();
                return;
            }

            AsyncRunner.LogException(ex);
        }

        private void OnNewFaxes(IReadOnlyList<NewFaxNotification> rows)
        {
            if (IsDisposed || rows == null || rows.Count == 0)
                return;

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<IReadOnlyList<NewFaxNotification>>(OnNewFaxes), rows);
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }

            var count = rows.Count;
            var message = count == 1
                ? $"وصل فاكس جديد: {rows[0].RegistryNo} — {rows[0].Subject}"
                : $"وصل {count} فاكس جديد إلى فرعك. اضغط للاطلاع.";

            UiToast.ShowInteractive(
                null,
                "فاكسات جديدة",
                message,
                SemanticStatus.Pending,
                () => _ = OpenNotificationFaxesAsync(rows),
                7000);
        }

        private async Task OpenNotificationFaxesAsync(IReadOnlyList<NewFaxNotification> rows)
        {
            RestoreFromTray();

            if (_activeKey != "faxes")
                _navRail.Select("faxes");
            else
                await RefreshActiveAsync();

            if (rows.Count == 1 && _activeFaxes != null)
                await _activeFaxes.OpenFaxAsync(rows[0].FaxId);
        }

        private sealed class FaxTrayRenderer : ToolStripProfessionalRenderer
        {
            public FaxTrayRenderer() : base(new FaxTrayColorTable())
            {
                RoundedEdges = false;
            }
        }

        private sealed class FaxTrayColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => FaxTheme.Surface;
            public override Color MenuBorder => FaxTheme.Border;
            public override Color MenuItemBorder => FaxTheme.Border;
            public override Color MenuItemSelected => FaxTheme.PrimarySoft;
            public override Color MenuItemSelectedGradientBegin => FaxTheme.PrimarySoft;
            public override Color MenuItemSelectedGradientEnd => FaxTheme.PrimarySoft;
            public override Color MenuItemPressedGradientBegin => FaxTheme.PrimarySoft;
            public override Color MenuItemPressedGradientEnd => FaxTheme.PrimarySoft;
            public override Color ImageMarginGradientBegin => FaxTheme.Surface;
            public override Color ImageMarginGradientMiddle => FaxTheme.Surface;
            public override Color ImageMarginGradientEnd => FaxTheme.Surface;
            public override Color SeparatorDark => FaxTheme.Border;
            public override Color SeparatorLight => FaxTheme.Border;
        }

        protected override void OnBreakpointChanged(UiBreakpoint breakpoint)
        {
            base.OnBreakpointChanged(breakpoint);
            var compact = breakpoint == UiBreakpoint.Compact;
            if (_navRail != null)
                _navRail.Collapsed = compact;
            _activeFaxes?.SetCompactMode(compact);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _services.ConnectionStateChanged -= OnConnectionStateChanged;
                _services.ManualRefreshRequested -= OnManualRefreshRequested;
                _notifier.NewFaxes -= OnNewFaxes;
                _notifier.Error -= OnNotifierError;
                _notifier.Dispose();
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayMenu.Dispose();
                _trayIconImage.Dispose();
                _retryTimer.Dispose();
                _bannerHideTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private async Task LoadLogoAsync()
        {
            try
            {
                var bytes = await _services.Gateway.GetLogoAsync();
                if (bytes != null && bytes.Length > 0)
                {
                    using var ms = new MemoryStream(bytes);
                    _logoBox.Image?.Dispose();
                    _logoBox.Image = Image.FromStream(ms);
                    _logoBox.Visible = true;
                    _brandMark.Visible = false;
                }
            }
            catch
            {
                // Logo is optional and must never block the main shell.
            }
        }

        private void OnConnectionStateChanged(ConnectionState state)
        {
            if (IsDisposed)
                return;

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<ConnectionState>(OnConnectionStateChanged), state);
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }

            switch (state)
            {
                case ConnectionState.Offline:
                    _bannerHideTimer.Stop();
                    _statusBadge.Status = SemanticStatus.Disconnected;
                    _statusBadge.Text = "غير متصل";
                    _statusBadge.Width = 110;
                    _banner.ShowMessage(
                        UiBannerKind.Danger,
                        "تعذر الاتصال بالخادم. تحقق من تشغيل الخادم والشبكة. ستتم إعادة المحاولة تلقائياً.");
                    if (!_retryTimer.Enabled)
                        _retryTimer.Start();
                    break;

                case ConnectionState.Retrying:
                    _bannerHideTimer.Stop();
                    _statusBadge.Status = SemanticStatus.Pending;
                    _statusBadge.Text = "جارٍ إعادة المحاولة";
                    _statusBadge.Width = 170;
                    _banner.ShowMessage(UiBannerKind.Warning, "جارٍ إعادة محاولة الاتصال بالخادم...");
                    break;

                case ConnectionState.Online:
                    _retryTimer.Stop();
                    _statusBadge.Status = SemanticStatus.Connected;
                    _statusBadge.Text = "متصل";
                    _statusBadge.Width = 110;
                    _banner.ShowMessage(UiBannerKind.Success, "تم استعادة الاتصال بالخادم.");
                    _bannerHideTimer.Stop();
                    _bannerHideTimer.Start();
                    break;
            }
        }

        private async Task RetryPingAsync()
        {
            if (_pingInProgress)
                return;

            _pingInProgress = true;
            try
            {
                _services.NotifyRetrying();
                await _services.Gateway.ServerNowAsync();
                _services.NotifySuccess();
                await RefreshActiveAsync();
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _services.NotifyFailure();
            }
            finally
            {
                _pingInProgress = false;
            }
        }

        private Task RefreshActiveAsync()
        {
            if (_activeKey == "presentations")
                return _presentations?.RefreshAsync() ?? Task.CompletedTask;
            return _activeFaxes?.RefreshAsync() ?? Task.CompletedTask;
        }

        private async Task NavigateAsync(string key)
        {
            _activeKey = key;
            if (_services.ConnectionState == ConnectionState.Online)
                _banner.Clear();

            _contentHost.Controls.Clear();

            switch (key)
            {
                case "faxes":
                    _activeFaxes ??= new ClientFaxListView(_services);
                    _contentHost.Controls.Add(_activeFaxes);
                    _activeFaxes.SetCompactMode(CurrentBreakpoint == UiBreakpoint.Compact);
                    await _activeFaxes.InitializeAsync();
                    break;

                case "presentations":
                    _presentations ??= new ClientPresentationsView(_services);
                    _contentHost.Controls.Add(_presentations);
                    await _presentations.InitializeAsync();
                    break;
            }
        }
    }
}



