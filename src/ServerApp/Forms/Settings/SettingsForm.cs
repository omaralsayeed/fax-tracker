using System.Drawing;
using System.Windows.Forms;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms.Settings
{
    internal sealed class SettingsForm : FaxForm
    {
        public SettingsForm(ServerServices services)
        {
            Text = "الإعدادات";
            ApplyDialogBounds(null, 620, 440);

            var header = new UiSectionHeader
            {
                Title = "إعدادات النظام",
                Subtitle = "إدارة الأفرع، جهات الوارد، الشعار، القوالب، والنسخ الاحتياطي"
            };

            var card = new UiCard { Dock = DockStyle.Fill };
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = true,
                BackColor = Color.Transparent,
                Padding = new Padding(FaxTheme.Space2)
            };

            var branchesBtn = CreateTile("الأفرع والمجندون", UiButtonVariant.Primary);
            branchesBtn.Click += (_, _) => { using var f = new BranchesForm(services); f.ShowDialog(this); };

            var sourcesBtn = CreateTile("جهات الوارد", UiButtonVariant.Outline);
            sourcesBtn.Click += (_, _) => { using var f = new SourcesForm(services); f.ShowDialog(this); };

            var logoBtn = CreateTile("الشعار والتذكير", UiButtonVariant.Outline);
            logoBtn.Click += (_, _) => { using var f = new LogoForm(services); f.ShowDialog(this); };

            var templatesBtn = CreateTile("قوالب الطباعة", UiButtonVariant.Outline);
            templatesBtn.Click += (_, _) => { using var f = new TemplatesForm(services); f.ShowDialog(this); };

            var backupBtn = CreateTile("النسخ الاحتياطي", UiButtonVariant.Outline);
            backupBtn.Click += (_, _) => UiDialog.ShowInfo(this, "النسخ الاحتياطي", "سيتم تفعيل النسخ الاحتياطي في المرحلة الخامسة (العمليات).");

            flow.Controls.Add(branchesBtn);
            flow.Controls.Add(sourcesBtn);
            flow.Controls.Add(logoBtn);
            flow.Controls.Add(templatesBtn);
            flow.Controls.Add(backupBtn);

            card.Controls.Add(flow);
            Controls.Add(card);
            Controls.Add(header);
        }

        private static UiButton CreateTile(string text, UiButtonVariant variant) => new UiButton
        {
            Text = text,
            Variant = variant,
            Width = 240,
            Height = 64,
            Margin = new Padding(8)
        };
    }
}
