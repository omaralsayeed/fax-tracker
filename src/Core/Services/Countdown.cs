using System;

namespace FaxTracker.Core.Services
{
    public readonly struct CountdownState
    {
        public CountdownState(string text, bool isDue, bool isOverdue, bool shouldRemind)
        {
            Text = text;
            IsDue = isDue;
            IsOverdue = isOverdue;
            ShouldRemind = shouldRemind;
        }

        public string Text { get; }
        public bool IsDue { get; }
        public bool IsOverdue { get; }
        public bool ShouldRemind { get; }
    }

    public static class Countdown
    {
        public static CountdownState Get(DateTime scheduledAt, DateTime serverNow, TimeSpan lead)
        {
            var remaining = scheduledAt - serverNow;

            if (remaining < TimeSpan.Zero)
            {
                var overdue = -remaining;
                return new CountdownState(
                    $"متأخر {FormatDuration(overdue)}",
                    isDue: true,
                    isOverdue: true,
                    shouldRemind: true);
            }

            if (remaining == TimeSpan.Zero)
            {
                return new CountdownState(
                    "الآن",
                    isDue: true,
                    isOverdue: false,
                    shouldRemind: true);
            }

            var shouldRemind = remaining <= lead;
            return new CountdownState(
                FormatDuration(remaining),
                isDue: false,
                isOverdue: false,
                shouldRemind: shouldRemind);
        }

        private static string FormatDuration(TimeSpan span)
        {
            if (span.TotalDays >= 1)
            {
                var days = (int)span.TotalDays;
                return $"{days} يوم {span.Hours:D2}:{span.Minutes:D2}:{span.Seconds:D2}";
            }

            return $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}";
        }
    }
}
