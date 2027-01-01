using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Api;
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
        private Action? _layoutTopBar;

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
                Height = 92,
                BackColor = FaxTheme.Surface
            };
            topBar.Paint += (_, e) =>
            {
                using var pen = new Pen(FaxTheme.BorderStrong, 1f);
                e.Graphics.DrawLine(pen, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };

            _brandMark = new UiBrandMark { Size = new Size(72, 72) };
            _logoBox = new PictureBox
            {
                Size = new Size(72, 72),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Visible = false
            };

            var titleLabel = new Label
            {
                AutoSize = true,
                Font = FaxTheme.MainWindowTitle,
                ForeColor = FaxTheme.Foreground,
                BackColor = Color.Transparent,
                Text = "نظام متابعة الفاكسات",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            var subtitleDivider = new Label
            {
                AutoSize = true,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.BorderStrong,
                BackColor = Color.Transparent,
                Text = "|",
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false
            };

            var subtitleLabel = new Label
            {
                AutoSize = true,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.MutedForeground,
                BackColor = Color.Transparent,
                Text = "المكتب الرئيسي  •  إدارة الفاكسات والإعدادات",
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };

            _statusBadge = new UiBadge
            {
                Status = SemanticStatus.Connected,
                Text = "متصل (admin)",
                Height = 34,
                AccessibleName = "حالة الاتصال"
            };

            var settingsBtn = new UiButton
            {
                Text = "الإعدادات",
                Variant = UiButtonVariant.Outline,
                Height = FaxTheme.ControlHeight
            };
            settingsBtn.FitWidth(124, 30);
            settingsBtn.Click += async (_, _) => await OpenSettingsAsync();

            topBar.Controls.Add(settingsBtn);
            topBar.Controls.Add(_statusBadge);
            topBar.Controls.Add(subtitleLabel);
            topBar.Controls.Add(subtitleDivider);
            topBar.Controls.Add(titleLabel);
            topBar.Controls.Add(_logoBox);
            topBar.Controls.Add(_brandMark);

            void LayoutTopBar()
            {
                var right = topBar.ClientSize.Width - FaxTheme.Space4;
                var h = topBar.ClientSize.Height;

                _statusBadge.Location = new Point(FaxTheme.Space4, (h - _statusBadge.Height) / 2);
                settingsBtn.Location = new Point(_statusBadge.Right + FaxTheme.Space3, (h - settingsBtn.Height) / 2);

                var logoLocation = new Point(right - _logoBox.Width, (h - _logoBox.Height) / 2);
                _logoBox.Location = logoLocation;
                _brandMark.Location = logoLocation;

                var brandVisual = _logoBox.Visible ? (Control)_logoBox : _brandMark;
                var textRight = brandVisual.Left - 14;
                var minLeft = settingsBtn.Right + 16;

                var titleSize = TextRenderer.MeasureText(titleLabel.Text, titleLabel.Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft);
                var dividerSize = TextRenderer.MeasureText(subtitleDivider.Text, subtitleDivider.Font, Size.Empty, TextFormatFlags.SingleLine);
                var subSize = TextRenderer.MeasureText(subtitleLabel.Text, subtitleLabel.Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.RightToLeft);

                var oneLineWidth = titleSize.Width + 10 + dividerSize.Width + 10 + subSize.Width;
                if (textRight - minLeft >= oneLineWidth)
                {
                    subtitleDivider.Visible = true;
                    titleLabel.Location = new Point(textRight - titleSize.Width, (h - titleLabel.Height) / 2);
                    subtitleDivider.Location = new Point(titleLabel.Left - 10 - dividerSize.Width, (h - subtitleDivider.Height) / 2);
                    subtitleLabel.Location = new Point(subtitleDivider.Left - 10 - subSize.Width, (h - subtitleLabel.Height) / 2 + 1);
                }
                else
                {
                    // Narrow fallback: stack both cleanly hugging the logo edge.
                    subtitleDivider.Visible = false;
                    var blockTop = Math.Max(8, (h - (titleLabel.Height + subtitleLabel.Height + 2)) / 2);
                    titleLabel.Location = new Point(Math.Max(minLeft, textRight - titleSize.Width), blockTop);
                    subtitleLabel.Location = new Point(Math.Max(minLeft, textRight - subSize.Width), blockTop + titleLabel.Height + 2);
                }
            }

            topBar.Resize += (_, _) => LayoutTopBar();
            _statusBadge.SizeChanged += (_, _) => LayoutTopBar();
            _layoutTopBar = LayoutTopBar;

            _navRail = new UiNavRail();
            _navRail.SetItems(new[]
            {
                new UiNavItem("faxes", "الفاكسات", UiIcons.Fax),
                new UiNavItem("presentations", "العروض الشخصية", UiIcons.Users),
                new UiNavItem("archive", "الأرشيف", UiIcons.BoxArchive),
                new UiNavItem("trash", "سلة المحذوفات", UiIcons.TrashCan),
                new UiNavItem("audit", "سجل التدقيق", UiIcons.ChartColumn)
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
                var bytes = await _services.Settings.GetAsync(FaxTrackerApiClient.LogoKey);
                if (bytes != null && bytes.Length > 0)
                {
                    using var ms = new MemoryStream(bytes);
                    _logoBox.Image?.Dispose();
                    _logoBox.Image = Image.FromStream(ms);
                    _logoBox.Visible = true;
                    _brandMark.Visible = false;
                }
                else
                {
                    _logoBox.Visible = false;
                    _brandMark.Visible = true;
                }
            }
            catch
            {
                // Logo is optional.
                _logoBox.Visible = false;
                _brandMark.Visible = true;
            }
            finally
            {
                _layoutTopBar?.Invoke();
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

