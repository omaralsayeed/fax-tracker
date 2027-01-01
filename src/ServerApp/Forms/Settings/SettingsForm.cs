using System;
using System.Drawing;
using System.Windows.Forms;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms.Settings
{
    internal sealed class SettingsForm : FaxForm
    {
        private readonly FlowLayoutPanel _tiles;

        public SettingsForm(ServerServices services)
        {
            Text = "الإعدادات";
            ApplyDialogBounds(null, 760, 560);

            var header = new UiSectionHeader
            {
                Title = "إعدادات النظام",
                Subtitle = "إدارة الأفرع، جهات الوارد، الشعار، القوالب، والنسخ الاحتياطي"
            };

            var card = new UiCard { Dock = DockStyle.Fill, Padding = new Padding(FaxTheme.Space3) };
            _tiles = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = true,
                AutoScroll = true,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Color.Transparent,
                Padding = new Padding(FaxTheme.Space2),
                Margin = new Padding(0)
            };

            var branchesBtn = CreateTile("الأفرع والمجندون", UiIcons.Users, UiButtonVariant.Primary);
            branchesBtn.Click += (_, _) => { using var f = new BranchesForm(services); f.ShowDialog(this); };

            var sourcesBtn = CreateTile("جهات الوارد", UiIcons.Building, UiButtonVariant.Outline);
            sourcesBtn.Click += (_, _) => { using var f = new SourcesForm(services); f.ShowDialog(this); };

            var logoBtn = CreateTile("الشعار والتذكير", UiIcons.Bell, UiButtonVariant.Outline);
            logoBtn.Click += (_, _) => { using var f = new LogoForm(services); f.ShowDialog(this); };

            var templatesBtn = CreateTile("قوالب الطباعة", UiIcons.FileWord, UiButtonVariant.Outline);
            templatesBtn.Click += (_, _) => { using var f = new TemplatesForm(services); f.ShowDialog(this); };

            var backupBtn = CreateTile("النسخ الاحتياطي", UiIcons.Database, UiButtonVariant.Outline);
            backupBtn.Click += (_, _) => { using var f = new BackupForm(services); f.ShowDialog(this); };

            _tiles.Controls.Add(branchesBtn);
            _tiles.Controls.Add(sourcesBtn);
            _tiles.Controls.Add(logoBtn);
            _tiles.Controls.Add(templatesBtn);
            _tiles.Controls.Add(backupBtn);

            _tiles.Resize += (_, _) => ResizeTiles();
            card.Controls.Add(_tiles);
            Controls.Add(card);
            Controls.Add(header);
            Shown += (_, _) => ResizeTiles();
        }

        private static UiButton CreateTile(string text, string glyph, UiButtonVariant variant) => new UiButton
        {
            Text = text,
            IconGlyph = glyph,
            IconAboveText = true,
            Variant = variant,
            Width = 208,
            Height = 128,
            Margin = new Padding(6),
            AccessibleName = text,
            AccessibleDescription = "فتح إعدادات " + text
        };

        private void ResizeTiles()
        {
            if (_tiles == null || _tiles.ClientSize.Width <= 0)
                return;

            var scrollAllowance = _tiles.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0;
            var available = Math.Max(1, _tiles.ClientSize.Width - _tiles.Padding.Horizontal - scrollAllowance);
            var columns = available >= 660 ? 3 : available >= 420 ? 2 : 1;
            var tileWidth = Math.Max(160, (available - columns * 12) / columns);
            foreach (Control tile in _tiles.Controls)
            {
                if (tile.Width != tileWidth)
                    tile.Width = tileWidth;
            }
        }
    }
}
