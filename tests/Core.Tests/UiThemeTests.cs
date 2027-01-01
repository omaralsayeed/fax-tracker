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
            AssertMeetsWcagAa(FaxTheme.Foreground, FaxTheme.SurfaceMuted, "Foreground/SurfaceMuted");
            AssertMeetsWcagAa(FaxTheme.MutedForeground, FaxTheme.Surface, "MutedForeground/Surface");

            AssertMeetsWcagAa(FaxTheme.SidebarText, FaxTheme.Sidebar, "SidebarText/Sidebar");
            AssertMeetsWcagAa(FaxTheme.SidebarText, FaxTheme.SidebarHover, "SidebarText/SidebarHover");
            AssertMeetsWcagAa(FaxTheme.Primary, FaxTheme.SidebarActive, "Primary/SidebarActive");

            AssertMeetsWcagAa(FaxTheme.SidebarText, FaxTheme.Primary, "SidebarText/Primary");
            AssertMeetsWcagAa(FaxTheme.SidebarText, FaxTheme.Secondary, "SidebarText/Secondary");
            AssertMeetsWcagAa(FaxTheme.SidebarText, FaxTheme.PrimaryHover, "SidebarText/PrimaryHover");
            AssertMeetsWcagAa(Color.White, FaxTheme.ActivePressed, "White/ActivePressed");

            AssertMeetsWcagAa(FaxTheme.Primary, FaxTheme.PrimarySoft, "Primary/PrimarySoft");
            AssertMeetsWcagAa(FaxTheme.SuccessText, FaxTheme.SuccessSoft, "SuccessText/SuccessSoft");
            AssertMeetsWcagAa(FaxTheme.WarningText, FaxTheme.WarningSoft, "WarningText/WarningSoft");
            AssertMeetsWcagAa(FaxTheme.DangerText, FaxTheme.DangerSoft, "DangerText/DangerSoft");
            AssertMeetsWcagAa(FaxTheme.InfoText, FaxTheme.InfoSoft, "InfoText/InfoSoft");
            AssertMeetsWcagAa(FaxTheme.PendingText, FaxTheme.PendingSoft, "PendingText/PendingSoft");
        }

        [Theory]
        [InlineData(760, UiBreakpoint.Compact)]
        [InlineData(959, UiBreakpoint.Compact)]
        [InlineData(960, UiBreakpoint.Medium)]
        [InlineData(1279, UiBreakpoint.Medium)]
        [InlineData(1280, UiBreakpoint.Expanded)]
        [InlineData(1920, UiBreakpoint.Expanded)]
        public void Breakpoints_MapWidths(int width, UiBreakpoint expected)
        {
            Assert.Equal(expected, UiBreakpoints.For(width));
        }

        [Fact]
        public void Typography_UsesStandardizedSegoeUiScale()
        {
            Assert.StartsWith("Segoe UI", FaxTheme.MainWindowTitle.Name);
            Assert.Equal(18f, FaxTheme.MainWindowTitle.SizeInPoints);
            Assert.True(FaxTheme.MainWindowTitle.Bold);

            Assert.StartsWith("Segoe UI", FaxTheme.SectionHeader.Name);
            Assert.Equal(14f, FaxTheme.SectionHeader.SizeInPoints);
            Assert.True(FaxTheme.SectionHeader.Bold);

            Assert.StartsWith("Segoe UI", FaxTheme.DialogTitle.Name);
            Assert.Equal(14f, FaxTheme.DialogTitle.SizeInPoints);
            Assert.True(FaxTheme.DialogTitle.Bold);

            Assert.StartsWith("Segoe UI", FaxTheme.ButtonFont.Name);
            Assert.Equal(11f, FaxTheme.ButtonFont.SizeInPoints);

            Assert.StartsWith("Segoe UI", FaxTheme.NavFont.Name);
            Assert.Equal(11f, FaxTheme.NavFont.SizeInPoints);

            Assert.StartsWith("Segoe UI", FaxTheme.InputFont.Name);
            Assert.Equal(11f, FaxTheme.InputFont.SizeInPoints);

            Assert.StartsWith("Segoe UI", FaxTheme.DropdownFont.Name);
            Assert.Equal(11f, FaxTheme.DropdownFont.SizeInPoints);

            Assert.StartsWith("Segoe UI", FaxTheme.TableFont.Name);
            Assert.Equal(10f, FaxTheme.TableFont.SizeInPoints);

            Assert.StartsWith("Segoe UI", FaxTheme.Body.Name);
            Assert.Equal(10f, FaxTheme.Body.SizeInPoints);

            Assert.StartsWith("Segoe UI", FaxTheme.NotificationFont.Name);
            Assert.Equal(10f, FaxTheme.NotificationFont.SizeInPoints);
        }

        [Fact]
        public void FontAwesome_EmbeddedFont_LoadsSuccessfully()
        {
            Assert.True(FaxTracker.Core.Ui.Controls.UiIcons.IsLoaded, "Embedded Font Awesome 6 Free Solid font failed to load.");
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

            Assert.Equal(FaxTheme.PendingText, pending.ForeColor);
            Assert.Equal(FaxTheme.PendingSoft, pending.BackColor);

            Assert.Equal(FaxTheme.SuccessText, delivered.ForeColor);
            Assert.Equal(FaxTheme.SuccessSoft, delivered.BackColor);

            Assert.Equal(FaxTheme.InfoText, seen.ForeColor);
            Assert.Equal(FaxTheme.InfoSoft, seen.BackColor);

            Assert.Equal(FaxTheme.DangerText, overdue.ForeColor);
            Assert.Equal(FaxTheme.DangerSoft, overdue.BackColor);

            Assert.Equal(FaxTheme.MutedForeground, archived.ForeColor);
            Assert.Equal(FaxTheme.SurfaceMuted, archived.BackColor);

            Assert.Equal(FaxTheme.WarningText, presentationDue.ForeColor);
            Assert.Equal(FaxTheme.WarningSoft, presentationDue.BackColor);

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
