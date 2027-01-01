using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FaxTracker.Core.Ui.Theme
{
    public enum SemanticStatus
    {
        Pending,
        Delivered,
        Seen,
        Overdue,
        Archived,
        PresentationDue,
        Connected,
        Disconnected,
        Neutral
    }

    public readonly struct BadgeStyle
    {
        public BadgeStyle(Color backColor, Color foreColor, Color borderColor, string iconGlyph)
        {
            BackColor = backColor;
            ForeColor = foreColor;
            BorderColor = borderColor;
            IconGlyph = iconGlyph;
        }

        public Color BackColor { get; }
        public Color ForeColor { get; }
        public Color BorderColor { get; }
        public string IconGlyph { get; }
    }

    public static class FaxTheme
    {
        // Surface & text tokens (Modern Earthy / Premium Dashboard)
        public static readonly Color Background = ColorTranslator.FromHtml("#DCC7AA");      // Warm Beige — main app background
        public static readonly Color Surface = ColorTranslator.FromHtml("#F8F4ED");         // Cream White — cards, panels, tables
        public static readonly Color SurfaceMuted = ColorTranslator.FromHtml("#EADCC8");    // Soft Sand — secondary backgrounds / highlights
        public static readonly Color InputBack = ColorTranslator.FromHtml("#FFFFFF");       // Pure White — input backgrounds
        public static readonly Color InputBorder = ColorTranslator.FromHtml("#C8B49C");     // Warm Taupe-Sand — input borders
        public static readonly Color Foreground = ColorTranslator.FromHtml("#302923");      // Primary Text
        public static readonly Color MutedForeground = ColorTranslator.FromHtml("#806B5A"); // Secondary Text
        public static readonly Color Border = ColorTranslator.FromHtml("#C8B49C");          // Subtle dividers / card edges
        public static readonly Color BorderStrong = ColorTranslator.FromHtml("#A68A72");    // Taupe — strong borders & dividers

        // Sidebar / Navigation tokens
        public static readonly Color Sidebar = ColorTranslator.FromHtml("#4B2E1F");         // Dark Brown — sidebar background
        public static readonly Color SidebarHover = ColorTranslator.FromHtml("#6B422F");    // Chocolate Brown — hover item
        public static readonly Color SidebarActive = ColorTranslator.FromHtml("#EADCC8");   // Soft Sand — selected sidebar item
        public static readonly Color SidebarText = ColorTranslator.FromHtml("#F8F4ED");     // Cream White — sidebar text/icons
        public static readonly Color SidebarMuted = ColorTranslator.FromHtml("#D8C3AA");    // Muted warm sand — sidebar section label

        // Brand & interaction tokens
        public static readonly Color Primary = ColorTranslator.FromHtml("#4B2E1F");         // Dark Brown — primary buttons & active states
        public static readonly Color Secondary = ColorTranslator.FromHtml("#6B422F");       // Chocolate Brown — secondary buttons
        public static readonly Color Active = ColorTranslator.FromHtml("#4B2E1F");          // Active accent
        public static readonly Color ActivePressed = ColorTranslator.FromHtml("#302923");   // Button pressed
        public static readonly Color PrimaryHover = ColorTranslator.FromHtml("#806047");    // Button hover
        public static readonly Color PrimarySoft = ColorTranslator.FromHtml("#EADCC8");     // Soft Sand — selected items / soft highlight

        public static readonly Color Accent = ColorTranslator.FromHtml("#6B422F");
        public static readonly Color AccentSoft = ColorTranslator.FromHtml("#EADCC8");

        // Semantic status colors (official hues + accessible text/soft/border pairs)
        public static readonly Color Success = ColorTranslator.FromHtml("#718B68");         // Sage Green
        public static readonly Color SuccessText = ColorTranslator.FromHtml("#3D5237");
        public static readonly Color SuccessSoft = ColorTranslator.FromHtml("#E8EFE6");
        public static readonly Color SuccessBorder = ColorTranslator.FromHtml("#B6C9B0");

        public static readonly Color Warning = ColorTranslator.FromHtml("#D9A441");         // Warm Amber
        public static readonly Color WarningText = ColorTranslator.FromHtml("#7A5610");
        public static readonly Color WarningSoft = ColorTranslator.FromHtml("#FBF2DE");
        public static readonly Color WarningBorder = ColorTranslator.FromHtml("#E8C984");

        public static readonly Color Danger = ColorTranslator.FromHtml("#B85C50");          // Muted Red
        public static readonly Color DangerHover = ColorTranslator.FromHtml("#964439");
        public static readonly Color DangerText = ColorTranslator.FromHtml("#7C332A");
        public static readonly Color DangerSoft = ColorTranslator.FromHtml("#F6E4E1");
        public static readonly Color DangerBorder = ColorTranslator.FromHtml("#DFB2AC");

        public static readonly Color Info = ColorTranslator.FromHtml("#66879A");            // Dusty Blue
        public static readonly Color InfoText = ColorTranslator.FromHtml("#37505E");
        public static readonly Color InfoSoft = ColorTranslator.FromHtml("#E4ECF1");
        public static readonly Color InfoBorder = ColorTranslator.FromHtml("#B5C9D5");

        public static readonly Color Pending = ColorTranslator.FromHtml("#D28B52");         // Soft Orange
        public static readonly Color PendingText = ColorTranslator.FromHtml("#7E471C");
        public static readonly Color PendingSoft = ColorTranslator.FromHtml("#F9EAE0");
        public static readonly Color PendingBorder = ColorTranslator.FromHtml("#E6C1A3");

        public static readonly Color BrandGradientStart = ColorTranslator.FromHtml("#E6D5BD");
        public static readonly Color BrandGradientEnd = ColorTranslator.FromHtml("#D2B896");

        public static readonly Color RowAlt = ColorTranslator.FromHtml("#F2ECE2");
        public static readonly Color Shadow = Color.FromArgb(20, 48, 41, 35);

        // Typography (standardized Windows-native Segoe UI)
        public const string FontFamilyName = "Segoe UI";
        private const string SemiboldFontFamilyName = "Segoe UI Semibold";

        private static readonly bool HasSemiboldFamily = CheckFontInstalled(SemiboldFontFamilyName);

        private static bool CheckFontInstalled(string familyName)
        {
            try
            {
                using var test = new Font(familyName, 10f, FontStyle.Regular, GraphicsUnit.Point);
                return string.Equals(test.Name, familyName, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static Font CreateSemibold(float sizePt) =>
            HasSemiboldFamily
                ? new Font(SemiboldFontFamilyName, sizePt, FontStyle.Regular, GraphicsUnit.Point)
                : new Font(FontFamilyName, sizePt, FontStyle.Bold, GraphicsUnit.Point);

        // Role-specific typography tokens
        public static readonly Font MainWindowTitle = new Font(FontFamilyName, 18f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font SectionHeader = new Font(FontFamilyName, 14f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font DialogTitle = new Font(FontFamilyName, 14f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font ButtonFont = CreateSemibold(11f);
        public static readonly Font NavFont = CreateSemibold(11f);
        public static readonly Font NavFontActive = new Font(FontFamilyName, 11f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font InputFont = new Font(FontFamilyName, 11f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font DropdownFont = new Font(FontFamilyName, 11f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font TableFont = new Font(FontFamilyName, 10f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font TableBold = new Font(FontFamilyName, 10f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font NotificationFont = new Font(FontFamilyName, 10f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font NotificationTitleFont = new Font(FontFamilyName, 10f, FontStyle.Bold, GraphicsUnit.Point);

        // General aliases aligned to the standardized scale
        public static readonly Font HeadingLg = MainWindowTitle;
        public static readonly Font HeadingMd = SectionHeader;
        public static readonly Font HeadingSm = DialogTitle;
        public static readonly Font Body = new Font(FontFamilyName, 10f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font BodyBold = new Font(FontFamilyName, 10f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Caption = new Font(FontFamilyName, 9f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font CaptionBold = new Font(FontFamilyName, 9f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font SmallBold = new Font(FontFamilyName, 9f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font IconFont = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font IconFontLg = new Font("Segoe UI", 16f, FontStyle.Regular, GraphicsUnit.Point);

        public static readonly Size ButtonSize = new Size(120, 40);
        public static readonly Size CompactButtonSize = new Size(96, 36);

        // Radii & spacing (DIP)
        public const int RadiusCard = 10;
        public const int RadiusControl = 8;
        public const int RadiusPill = 12;

        public const int Space1 = 4;
        public const int Space2 = 8;
        public const int Space3 = 12;
        public const int Space4 = 16;
        public const int Space6 = 24;
        public const int Space8 = 32;

        public const int ControlHeight = 40;
        public const int CompactControlHeight = 36;
        public const int MinWindowWidth = 760;
        public const int MinWindowHeight = 520;

        public static BadgeStyle Status(SemanticStatus status) => status switch
        {
            SemanticStatus.Pending => new BadgeStyle(PendingSoft, PendingText, PendingBorder, "●"),
            SemanticStatus.Delivered => new BadgeStyle(SuccessSoft, SuccessText, SuccessBorder, "✓"),
            SemanticStatus.Seen => new BadgeStyle(InfoSoft, InfoText, InfoBorder, "◉"),
            SemanticStatus.Overdue => new BadgeStyle(DangerSoft, DangerText, DangerBorder, "!"),
            SemanticStatus.Archived => new BadgeStyle(SurfaceMuted, MutedForeground, Border, "■"),
            SemanticStatus.PresentationDue => new BadgeStyle(WarningSoft, WarningText, WarningBorder, "◷"),
            SemanticStatus.Connected => new BadgeStyle(SuccessSoft, SuccessText, SuccessBorder, "●"),
            SemanticStatus.Disconnected => new BadgeStyle(DangerSoft, DangerText, DangerBorder, "✕"),
            _ => new BadgeStyle(SurfaceMuted, MutedForeground, Border, "•")
        };

        public static Color ResolveOpaqueBackColor(Control? control)
        {
            var current = control;
            while (current != null)
            {
                if (current.BackColor != Color.Transparent && current.BackColor.A == 255)
                    return current.BackColor;
                current = current.Parent;
            }
            return Background;
        }

        public static LinearGradientBrush CreateBrandGradient(Rectangle bounds, float angle = 135f)
        {
            var safe = new Rectangle(
                bounds.X,
                bounds.Y,
                Math.Max(1, bounds.Width),
                Math.Max(1, bounds.Height));
            return new LinearGradientBrush(safe, BrandGradientStart, BrandGradientEnd, angle);
        }

        public static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            var d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            var arc = new Rectangle(bounds.Location, new Size(d, d));

            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - d;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - d;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
