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
using FaxTracker.ServerApp.Forms.Settings;

namespace FaxTracker.ServerApp.Forms
{
    internal sealed class MainForm : FaxForm
    {
        private readonly ServerServices _services;
        private readonly UiNavRail _navRail;
        private readonly Panel _contentHost;
        private readonly UiBadge _statusBadge;
        private readonly PictureBox _logoBox;
        private readonly UiBanner _banner;

        private FaxListView? _activeFaxes;
        private PresentationsView? _presentations;
        private FaxListView? _archivedFaxes;
        private FaxListView? _trashFaxes;
        private AuditLogView? _auditLog;

        public MainForm(ServerServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));

            Text = "نظام متابعة الفاكسات — المكتب الرئيسي";
            MinimumSize = new Size(FaxTheme.MinWindowWidth, FaxTheme.MinWindowHeight);
            ClientSize = new Size(1366, 768);
            StartPosition = FormStartPosition.CenterScreen;
            Padding = new Padding(0);

            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = FaxTheme.Surface,
                Padding = new Padding(FaxTheme.Space4, FaxTheme.Space2, FaxTheme.Space4, FaxTheme.Space2)
            };

            _logoBox = new PictureBox
            {
                Dock = DockStyle.Left,
                Width = 40,
                SizeMode = PictureBoxSizeMode.Zoom,
                Visible = false
            };

            var titleLabel = new Label
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                Text = "مكتب المتابعة — إدارة الفاكسات",
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 8, 8, 0)
            };

            var rightBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = FaxTheme.Surface,
                Padding = new Padding(0, 2, 0, 2)
            };

            _statusBadge = new UiBadge
            {
                Status = SemanticStatus.Connected,
                Text = "متصل (admin)",
                Width = 148,
                Height = 32,
                Margin = new Padding(8, 2, 8, 2)
            };

            var settingsBtn = new UiButton
            {
                Text = "الإعدادات",
                Variant = UiButtonVariant.Outline,
                Width = 110,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, 8, 0)
            };
            settingsBtn.Click += async (_, _) => await OpenSettingsAsync();

            rightBar.Controls.Add(settingsBtn);
            rightBar.Controls.Add(_statusBadge);

            topBar.Controls.Add(rightBar);
            topBar.Controls.Add(titleLabel);
            topBar.Controls.Add(_logoBox);

            _navRail = new UiNavRail();
            _navRail.SetItems(new[]
            {
                new UiNavItem("faxes", "الفاكسات", "📄"),
                new UiNavItem("presentations", "العروض الشخصية", "⏱"),
                new UiNavItem("archive", "الأرشيف", "🗂"),
                new UiNavItem("trash", "سلة المحذوفات", "🗑"),
                new UiNavItem("audit", "سجل التدقيق", "🛡")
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

            Shown += async (_, _) =>
            {
                await LoadLogoAsync();
                await NavigateAsync("faxes");
            };
        }

        protected override void OnBreakpointChanged(UiBreakpoint breakpoint)
        {
            base.OnBreakpointChanged(breakpoint);
            var compact = breakpoint == UiBreakpoint.Compact;
            if (_navRail != null)
                _navRail.Collapsed = compact;
            _activeFaxes?.SetCompactMode(compact);
            _archivedFaxes?.SetCompactMode(compact);
            _trashFaxes?.SetCompactMode(compact);
        }

        private async Task LoadLogoAsync()
        {
            try
            {
                var bytes = await _services.Settings.GetAsync(SettingsRepository.LogoKey);
                if (bytes != null && bytes.Length > 0)
                {
                    using var ms = new MemoryStream(bytes);
                    _logoBox.Image?.Dispose();
                    _logoBox.Image = Image.FromStream(ms);
                    _logoBox.Visible = true;
                }
            }
            catch
            {
                // Logo is optional.
            }
        }

        private async Task OpenSettingsAsync()
        {
            using var form = new SettingsForm(_services);
            form.ShowDialog(this);
            await LoadLogoAsync();
            if (_activeFaxes != null && _contentHost.Controls.Contains(_activeFaxes))
                await _activeFaxes.InitializeAsync();
        }

        private async Task NavigateAsync(string key)
        {
            _banner.Clear();
            _contentHost.Controls.Clear();

            switch (key)
            {
                case "faxes":
                    _activeFaxes ??= new FaxListView(_services, FaxScope.Active);
                    _contentHost.Controls.Add(_activeFaxes);
                    _activeFaxes.SetCompactMode(CurrentBreakpoint == UiBreakpoint.Compact);
                    await _activeFaxes.InitializeAsync();
                    break;

                case "presentations":
                    _presentations ??= new PresentationsView(_services);
                    _contentHost.Controls.Add(_presentations);
                    await _presentations.LoadAsync();
                    break;

                case "archive":
                    _archivedFaxes ??= new FaxListView(_services, FaxScope.Archived);
                    _contentHost.Controls.Add(_archivedFaxes);
                    _archivedFaxes.SetCompactMode(CurrentBreakpoint == UiBreakpoint.Compact);
                    await _archivedFaxes.InitializeAsync();
                    break;

                case "trash":
                    _trashFaxes ??= new FaxListView(_services, FaxScope.Trash);
                    _contentHost.Controls.Add(_trashFaxes);
                    _trashFaxes.SetCompactMode(CurrentBreakpoint == UiBreakpoint.Compact);
                    await _trashFaxes.InitializeAsync();
                    break;

                case "audit":
                    _auditLog ??= new AuditLogView(_services);
                    _contentHost.Controls.Add(_auditLog);
                    await _auditLog.LoadAsync();
                    break;
            }
        }
    }
}
