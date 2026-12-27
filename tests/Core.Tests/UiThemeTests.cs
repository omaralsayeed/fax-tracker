using System;
using System.Drawing;
using FaxTracker.Core.Ui.Theme;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class UiThemeTests
    {
        [Fact]
        public void Theme_KeyTextPairs_MeetWCAGAA()
        {
            AssertMeetsWcagAa(FaxTheme.Foreground, FaxTheme.Background, "Foreground/Background");
            AssertMeetsWcagAa(FaxTheme.Foreground, FaxTheme.Surface, "Foreground/Surface");
            AssertMeetsWcagAa(FaxTheme.MutedForeground, FaxTheme.Surface, "MutedForeground/Surface");
            AssertMeetsWcagAa(FaxTheme.MutedForeground, FaxTheme.SurfaceMuted, "MutedForeground/SurfaceMuted");

            AssertMeetsWcagAa(Color.White, FaxTheme.Primary, "White/Primary");
            AssertMeetsWcagAa(Color.White, FaxTheme.PrimaryHover, "White/PrimaryHover");
            AssertMeetsWcagAa(Color.White, FaxTheme.Accent, "White/Accent");
            AssertMeetsWcagAa(Color.White, FaxTheme.Success, "White/Success");
            AssertMeetsWcagAa(Color.White, FaxTheme.Danger, "White/Danger");
            AssertMeetsWcagAa(Color.White, FaxTheme.Info, "White/Info");

            AssertMeetsWcagAa(FaxTheme.Primary, FaxTheme.PrimarySoft, "Primary/PrimarySoft");
            AssertMeetsWcagAa(FaxTheme.Accent, FaxTheme.AccentSoft, "Accent/AccentSoft");
            AssertMeetsWcagAa(FaxTheme.Success, FaxTheme.SuccessSoft, "Success/SuccessSoft");
            AssertMeetsWcagAa(FaxTheme.Warning, FaxTheme.WarningSoft, "Warning/WarningSoft");
            AssertMeetsWcagAa(FaxTheme.Danger, FaxTheme.DangerSoft, "Danger/DangerSoft");
            AssertMeetsWcagAa(FaxTheme.Info, FaxTheme.InfoSoft, "Info/InfoSoft");
        }

        [Theory]
        [InlineData(1024, UiBreakpoint.Compact)]
        [InlineData(1099, UiBreakpoint.Compact)]
        [InlineData(1100, UiBreakpoint.Medium)]
        [InlineData(1439, UiBreakpoint.Medium)]
        [InlineData(1440, UiBreakpoint.Expanded)]
        [InlineData(1920, UiBreakpoint.Expanded)]
        public void Breakpoints_MapWidths(int width, UiBreakpoint expected)
        {
            Assert.Equal(expected, UiBreakpoints.For(width));
        }

        [Fact]
        public void StatusColors_AreSemantic()
        {
            var pending = FaxTheme.Status(SemanticStatus.Pending);
            var delivered = FaxTheme.Status(SemanticStatus.Delivered);
            var seen = FaxTheme.Status(SemanticStatus.Seen);
            var overdue = FaxTheme.Status(SemanticStatus.Overdue);
            var archived = FaxTheme.Status(SemanticStatus.Archived);
            var presentationDue = FaxTheme.Status(SemanticStatus.PresentationDue);

            Assert.Equal(FaxTheme.Warning, pending.ForeColor);
            Assert.Equal(FaxTheme.WarningSoft, pending.BackColor);

            Assert.Equal(FaxTheme.Success, delivered.ForeColor);
            Assert.Equal(FaxTheme.SuccessSoft, delivered.BackColor);

            Assert.Equal(FaxTheme.Info, seen.ForeColor);
            Assert.Equal(FaxTheme.InfoSoft, seen.BackColor);

            Assert.Equal(FaxTheme.Danger, overdue.ForeColor);
            Assert.Equal(FaxTheme.DangerSoft, overdue.BackColor);

            Assert.Equal(FaxTheme.MutedForeground, archived.ForeColor);
            Assert.Equal(FaxTheme.SurfaceMuted, archived.BackColor);

            Assert.Equal(FaxTheme.Accent, presentationDue.ForeColor);
            Assert.Equal(FaxTheme.AccentSoft, presentationDue.BackColor);

            Assert.False(string.IsNullOrWhiteSpace(pending.IconGlyph));
            Assert.False(string.IsNullOrWhiteSpace(delivered.IconGlyph));
            Assert.False(string.IsNullOrWhiteSpace(overdue.IconGlyph));
        }

        private static void AssertMeetsWcagAa(Color foreground, Color background, string pairName)
        {
            var ratio = ContrastRatio(foreground, background);
            Assert.True(ratio >= 4.5, $"{pairName} contrast ratio {ratio:F2} is below WCAG AA (4.5).");
        }

        private static double ContrastRatio(Color a, Color b)
        {
            var l1 = RelativeLuminance(a);
            var l2 = RelativeLuminance(b);
            var lighter = Math.Max(l1, l2);
            var darker = Math.Min(l1, l2);
            return (lighter + 0.05) / (darker + 0.05);
        }

        private static double RelativeLuminance(Color c)
        {
            static double Channel(byte v)
            {
                var s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }
    }
}
