using System;
using System.Collections.Generic;
using System.Linq;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Services
{
    public static class FaxValidator
    {
        public const int MaxSubjectLength = 500;

        public static IReadOnlyList<string> Validate(FaxInput? input)
        {
            var errors = new List<string>();

            if (input == null)
            {
                errors.Add("بيانات الفاكس مطلوبة.");
                return errors;
            }

            if (string.IsNullOrWhiteSpace(input.Subject))
                errors.Add("موضوع الفاكس مطلوب.");
            else if (input.Subject.Trim().Length > MaxSubjectLength)
                errors.Add($"موضوع الفاكس يجب ألا يتجاوز {MaxSubjectLength} حرفاً.");

            if (input.SourceId <= 0)
                errors.Add("جهة الوارد مطلوبة.");

            if (input.Recipients == null || input.Recipients.Count == 0)
            {
                errors.Add("يجب اختيار فرع واحد على الأقل.");
            }
            else
            {
                if (input.Recipients.Any(r => r == null || r.BranchId <= 0))
                    errors.Add("تم تحديد فرع غير صالح.");

                var uniqueBranchCount = input.Recipients
                    .Where(r => r != null && r.BranchId > 0)
                    .Select(r => r.BranchId)
                    .Distinct()
                    .Count();

                if (uniqueBranchCount != input.Recipients.Count(r => r != null && r.BranchId > 0))
                    errors.Add("لا يمكن تكرار نفس الفرع أكثر من مرة.");
            }

            if (input.Presentation != null && input.Presentation.ScheduledAt == default)
                errors.Add("تاريخ ووقت العرض الشخصي مطلوب.");

            return errors;
        }
    }
}
