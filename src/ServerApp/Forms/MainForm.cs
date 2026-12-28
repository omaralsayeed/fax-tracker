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
        private readonly UiBrandMark _brandMark;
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
                Text = "المكتب الرئيسي  •  إدارة الفاكسات والإعدادات",
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };

            _statusBadge = new UiBadge
            {
                Status = SemanticStatus.Connected,
                Text = "متصل (admin)",
                Height = 32,
                AccessibleName = "حالة الاتصال"
            };

            var settingsBtn = new UiButton
            {
                Text = "الإعدادات",
                Variant = UiButtonVariant.Outline,
                Width = 112,
                Height = FaxTheme.CompactControlHeight
            };
            settingsBtn.Click += async (_, _) => await OpenSettingsAsync();

            topBar.Controls.Add(settingsBtn);
            topBar.Controls.Add(_statusBadge);
            topBar.Controls.Add(subtitleLabel);
            topBar.Controls.Add(titleLabel);
            topBar.Controls.Add(_logoBox);
            topBar.Controls.Add(_brandMark);

            topBar.Resize += (_, _) =>
            {
                var right = topBar.ClientSize.Width - FaxTheme.Space4;
                Control brandVisual = _logoBox.Visible ? (Control)_logoBox : _brandMark;

                _statusBadge.Location = new Point(FaxTheme.Space4, (topBar.Height - _statusBadge.Height) / 2);
                settingsBtn.Location = new Point(_statusBadge.Right + FaxTheme.Space2, (topBar.Height - settingsBtn.Height) / 2);

                brandVisual.Location = new Point(right - brandVisual.Width, (topBar.Height - brandVisual.Height) / 2);
                var textRight = brandVisual.Left - 12;
                var textLeft = Math.Max(settingsBtn.Right + 20, textRight - 560);
                var textWidth = Math.Max(80, textRight - textLeft);
                titleLabel.SetBounds(textLeft, 12, textWidth, 24);
                subtitleLabel.SetBounds(textLeft, 34, textWidth, 18);
            };
            _statusBadge.SizeChanged += (_, _) => topBar.PerformLayout();

            _navRail = new UiNavRail();
            _navRail.SetItems(new[]
            {
                new UiNavItem("faxes", "الفاكسات", "\uE749"),
                new UiNavItem("presentations", "العروض الشخصية", "\uE823"),
                new UiNavItem("archive", "الأرشيف", "\uE8B7"),
                new UiNavItem("trash", "سلة المحذوفات", "\uE74D"),
                new UiNavItem("audit", "سجل التدقيق", "\uE7C3")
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

