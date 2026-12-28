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
        // Surface & text tokens
        public static readonly Color Background = ColorTranslator.FromHtml("#F6F7FB");
        public static readonly Color Surface = ColorTranslator.FromHtml("#FFFFFF");
        public static readonly Color SurfaceMuted = ColorTranslator.FromHtml("#F1F5F9");
        public static readonly Color Foreground = ColorTranslator.FromHtml("#0F172A");
        public static readonly Color MutedForeground = ColorTranslator.FromHtml("#475569");
        public static readonly Color Border = ColorTranslator.FromHtml("#E2E8F0");
        public static readonly Color BorderStrong = ColorTranslator.FromHtml("#CBD5E1");

        // Brand & semantic tokens
        public static readonly Color Primary = ColorTranslator.FromHtml("#4F46E5");
        public static readonly Color PrimaryHover = ColorTranslator.FromHtml("#4338CA");
        public static readonly Color PrimarySoft = ColorTranslator.FromHtml("#EEF2FF");

        public static readonly Color Accent = ColorTranslator.FromHtml("#0E7490");
        public static readonly Color AccentSoft = ColorTranslator.FromHtml("#ECFEFF");

        public static readonly Color Success = ColorTranslator.FromHtml("#047857");
        public static readonly Color SuccessSoft = ColorTranslator.FromHtml("#ECFDF5");

        public static readonly Color Warning = ColorTranslator.FromHtml("#B45309");
        public static readonly Color WarningSoft = ColorTranslator.FromHtml("#FEF3C7");

        public static readonly Color Danger = ColorTranslator.FromHtml("#B91C1C");
        public static readonly Color DangerHover = ColorTranslator.FromHtml("#991B1B");
        public static readonly Color DangerSoft = ColorTranslator.FromHtml("#FEF2F2");

        public static readonly Color Info = ColorTranslator.FromHtml("#2563EB");
        public static readonly Color InfoSoft = ColorTranslator.FromHtml("#EFF6FF");

        public static readonly Color BrandGradientStart = ColorTranslator.FromHtml("#4F46E5");
        public static readonly Color BrandGradientEnd = ColorTranslator.FromHtml("#7C3AED");

        public static readonly Color RowAlt = ColorTranslator.FromHtml("#F8FAFC");
        public static readonly Color Shadow = Color.FromArgb(18, 15, 23, 42);

        // Typography
        private const string FontFamilyName = "Segoe UI";

        public static readonly Font HeadingLg = new Font(FontFamilyName, 20f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font HeadingMd = new Font(FontFamilyName, 16.5f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font HeadingSm = new Font(FontFamilyName, 13f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Body = new Font(FontFamilyName, 10.5f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font BodyBold = new Font(FontFamilyName, 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Caption = new Font(FontFamilyName, 9f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font CaptionBold = new Font(FontFamilyName, 9f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font ButtonFont = new Font(FontFamilyName, 10f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font TableFont = new Font(FontFamilyName, 10f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font TableBold = new Font(FontFamilyName, 10f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font SmallBold = new Font(FontFamilyName, 9f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font IconFont = new Font("Segoe MDL2 Assets", 11.5f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font IconFontLg = new Font("Segoe MDL2 Assets", 19f, FontStyle.Regular, GraphicsUnit.Point);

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
        public const int MinWindowWidth = 1024;
        public const int MinWindowHeight = 720;

        public static BadgeStyle Status(SemanticStatus status) => status switch
        {
            SemanticStatus.Pending => new BadgeStyle(WarningSoft, Warning, Color.FromArgb(253, 230, 138), "●"),
            SemanticStatus.Delivered => new BadgeStyle(SuccessSoft, Success, Color.FromArgb(167, 243, 208), "✓"),
            SemanticStatus.Seen => new BadgeStyle(InfoSoft, Info, Color.FromArgb(191, 219, 254), "◉"),
            SemanticStatus.Overdue => new BadgeStyle(DangerSoft, Danger, Color.FromArgb(254, 202, 202), "!"),
            SemanticStatus.Archived => new BadgeStyle(SurfaceMuted, MutedForeground, Border, "■"),
            SemanticStatus.PresentationDue => new BadgeStyle(AccentSoft, Accent, Color.FromArgb(165, 243, 252), "◷"),
            SemanticStatus.Connected => new BadgeStyle(SuccessSoft, Success, Color.FromArgb(167, 243, 208), "●"),
            SemanticStatus.Disconnected => new BadgeStyle(DangerSoft, Danger, Color.FromArgb(254, 202, 202), "✕"),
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
