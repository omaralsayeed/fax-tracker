using System;
using System.Collections.Generic;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Services
{
    /// <summary>
    /// Builds the detail lines shown on the fax details screen, ordered by priority.
    /// Each line is formatted as "label : value".
    /// </summary>
    public static class FaxInfoLines
    {
        public static IReadOnlyList<(string Text, bool Heading)> Build(FaxDetails d)
        {
            if (d == null)
                throw new ArgumentNullException(nameof(d));

            var lines = new List<(string, bool)>();

            void Add(string label, string? value, bool heading = false)
            {
                var trimmed = value?.Trim();
                var text = string.IsNullOrEmpty(trimmed) ? "—" : trimmed;
                lines.Add(($"{label} : {text}", heading));
            }

            Add("رقم القيد", d.RegistryNo, true);
            Add("الموضوع", d.Subject, true);
            Add("جهة الوارد", d.SourceName);
            Add("تاريخ التسجيل", d.CreatedAt.ToString("yyyy-MM-dd HH:mm"));
            Add("تأشيرة رئيس الشعبة", d.HeadEndorsement);
            Add("تأشيرة النائب", d.DeputyEndorsement);

            if (d.Presentation == null)
            {
                Add("العرض الشخصي", "لا يوجد عرض شخصي");
            }
            else
            {
                var p = d.Presentation;
                Add("مقدم العرض", p.Presenter);
                Add("موعد العرض", p.ScheduledAt.ToString("yyyy-MM-dd HH:mm"));
                Add("حالة العرض", p.PresentedAt.HasValue
                    ? $"تم العرض ({p.PresentedAt:yyyy-MM-dd HH:mm})"
                    : "قيد الانتظار");
                Add("ملاحظات العرض", p.Notes);
            }

            Add("الحالة", d.IsArchived ? "مؤرشف" : "نشط");

            foreach (var r in d.Recipients)
            {
                Add("الفرع", r.BranchName, true);
                Add("حالة التسليم", r.ReceivedAt.HasValue ? "تم التسليم" : "لم يُسلَّم");
                Add("المستلم", r.ReceiverName);
                Add("وقت الاستلام", r.ReceivedAt?.ToString("yyyy-MM-dd HH:mm"));
                Add("أول مشاهدة", r.FirstSeenAt?.ToString("yyyy-MM-dd HH:mm") ?? "لم يُشاهد");
                Add("آخر مشاهدة", r.LastSeenAt?.ToString("yyyy-MM-dd HH:mm"));
            }

            return lines;
        }
    }
}
