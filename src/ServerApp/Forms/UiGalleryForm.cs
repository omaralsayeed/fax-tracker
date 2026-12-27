using System;
using System.Drawing;
using System.Windows.Forms;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms
{
    public sealed class UiGalleryForm : FaxForm
    {
        public UiGalleryForm()
        {
            Text = "معرض مكونات الواجهة — نظام متابعة الفاكسات";
            MinimumSize = new Size(FaxTheme.MinWindowWidth, FaxTheme.MinWindowHeight);
            ClientSize = new Size(1200, 780);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = FaxTheme.Background };
            var stack = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(FaxTheme.Space4)
            };

            stack.Controls.Add(new UiSectionHeader
            {
                Title = "نظام التصميم والمكونات الحديثة",
                Subtitle = "معاينة الحالات والألوان والاستجابة باللغة العربية RTL",
                Width = 1080
            });

            var statsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Width = 1080 };
            statsRow.Controls.Add(new UiStatCard { Title = "إجمالي الفاكسات", Value = "128", AccentColor = FaxTheme.Primary, Width = 240, Margin = new Padding(6) });
            statsRow.Controls.Add(new UiStatCard { Title = "تم التسليم", Value = "94", AccentColor = FaxTheme.Success, Width = 240, Margin = new Padding(6) });
            statsRow.Controls.Add(new UiStatCard { Title = "عروض قيد الانتظار", Value = "7", AccentColor = FaxTheme.Warning, Width = 240, Margin = new Padding(6) });
            statsRow.Controls.Add(new UiStatCard { Title = "متأخر", Value = "2", AccentColor = FaxTheme.Danger, Width = 240, Margin = new Padding(6) });
            stack.Controls.Add(statsRow);

            var buttonsCard = new UiCard { Width = 1080, Height = 120, Margin = new Padding(0, 12, 0, 12) };
            var btnFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
            btnFlow.Controls.Add(new UiButton { Text = "أساسي", Variant = UiButtonVariant.Primary, Margin = new Padding(6) });
            btnFlow.Controls.Add(new UiButton { Text = "ثانوي", Variant = UiButtonVariant.Secondary, Margin = new Padding(6) });
            btnFlow.Controls.Add(new UiButton { Text = "محدد", Variant = UiButtonVariant.Outline, Margin = new Padding(6) });
            btnFlow.Controls.Add(new UiButton { Text = "شفاف", Variant = UiButtonVariant.Ghost, Margin = new Padding(6) });
            btnFlow.Controls.Add(new UiButton { Text = "حذف", Variant = UiButtonVariant.Danger, Margin = new Padding(6) });
            btnFlow.Controls.Add(new UiButton { Text = "معطل", Variant = UiButtonVariant.Primary, Enabled = false, Margin = new Padding(6) });
            btnFlow.Controls.Add(new UiButton { Text = "تحميل", Variant = UiButtonVariant.Primary, IsLoading = true, Margin = new Padding(6) });
            buttonsCard.Controls.Add(btnFlow);
            stack.Controls.Add(buttonsCard);

            var badgesCard = new UiCard { Width = 1080, Height = 90, Margin = new Padding(0, 0, 0, 12) };
            var badgeFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
            badgeFlow.Controls.Add(new UiBadge { Status = SemanticStatus.Pending, Text = "قيد الانتظار", Margin = new Padding(6) });
            badgeFlow.Controls.Add(new UiBadge { Status = SemanticStatus.Delivered, Text = "تم التسليم", Margin = new Padding(6) });
            badgeFlow.Controls.Add(new UiBadge { Status = SemanticStatus.Seen, Text = "تمت المشاهدة", Margin = new Padding(6) });
            badgeFlow.Controls.Add(new UiBadge { Status = SemanticStatus.Overdue, Text = "متأخر", Margin = new Padding(6) });
            badgeFlow.Controls.Add(new UiBadge { Status = SemanticStatus.Archived, Text = "مؤرشف", Margin = new Padding(6) });
            badgeFlow.Controls.Add(new UiBadge { Status = SemanticStatus.PresentationDue, Text = "عرض شخصي", Margin = new Padding(6) });
            badgesCard.Controls.Add(badgeFlow);
            stack.Controls.Add(badgesCard);

            var inputsCard = new UiCard { Width = 1080, Height = 130, Margin = new Padding(0, 0, 0, 12) };
            var inputFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
            var errInput = new UiInput { Width = 240, Text = "قيمة غير صالحة", Margin = new Padding(6) };
            errInput.SetError("هذا الحقل مطلوب");
            inputFlow.Controls.Add(new UiInput { Width = 240, Text = "حقل إدخال عادي", Margin = new Padding(6) });
            inputFlow.Controls.Add(errInput);
            inputFlow.Controls.Add(new UiSwitch { Text = "عرض شخصي", Checked = true, Margin = new Padding(6) });
            inputFlow.Controls.Add(new UiCheckBox { Text = "عرض الأفرع الأخرى", Checked = true, Margin = new Padding(6) });
            inputsCard.Controls.Add(inputFlow);
            stack.Controls.Add(inputsCard);

            var banner = new UiBanner { Width = 1080 };
            banner.ShowMessage(UiBannerKind.Info, "تم الاتصال بخادم قاعدة البيانات بنجاح.");
            stack.Controls.Add(banner);

            scroll.Controls.Add(stack);
            Controls.Add(scroll);
        }
    }
}
