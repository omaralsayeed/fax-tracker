using System;
using FaxTracker.Core.Services;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class CountdownTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 26, 12, 0, 0);
        private static readonly TimeSpan Lead = TimeSpan.FromMinutes(30);

        [Fact]
        public void ThirtyOneMinutesBefore_NoRemind()
        {
            var state = Countdown.Get(Now.AddMinutes(31), Now, Lead);

            Assert.False(state.IsDue);
            Assert.False(state.IsOverdue);
            Assert.False(state.ShouldRemind);
            Assert.Equal("00:31:00", state.Text);
        }

        [Fact]
        public void ThirtyMinutesBefore_Remind()
        {
            var state = Countdown.Get(Now.AddMinutes(30), Now, Lead);

            Assert.False(state.IsDue);
            Assert.False(state.IsOverdue);
            Assert.True(state.ShouldRemind);
            Assert.Equal("00:30:00", state.Text);
        }

        [Fact]
        public void AtTime_IsDue()
        {
            var state = Countdown.Get(Now, Now, Lead);

            Assert.True(state.IsDue);
            Assert.False(state.IsOverdue);
            Assert.True(state.ShouldRemind);
        }

        [Fact]
        public void OneSecondAfter_IsOverdue()
        {
            var state = Countdown.Get(Now.AddSeconds(-1), Now, Lead);

            Assert.True(state.IsDue);
            Assert.True(state.IsOverdue);
            Assert.True(state.ShouldRemind);
            Assert.Contains("متأخر", state.Text);
        }

        [Fact]
        public void TwoDaysBefore_TextShowsDays()
        {
            var state = Countdown.Get(Now.AddDays(2).AddHours(3), Now, Lead);

            Assert.False(state.ShouldRemind);
            Assert.StartsWith("2 يوم", state.Text);
        }
    }
}
