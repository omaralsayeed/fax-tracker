using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace FaxTracker.Core.Ui.Controls
{
    /// <summary>
    /// Embedded Font Awesome 6 Free Solid icon font loader and shared glyph catalog.
    /// Always rendered via GDI+ (Graphics.DrawString) because PrivateFontCollection
    /// memory fonts are not reliably handled by GDI TextRenderer.
    /// </summary>
    public static class UiIcons
    {
        private const string ResourceName = "FaxTracker.Core.Assets.fa-solid-900.ttf";
        private static readonly object InitLock = new object();
        private static PrivateFontCollection? _fontCollection;
        private static FontFamily? _fontFamily;
        private static readonly ConcurrentDictionary<int, Font> FontCache = new ConcurrentDictionary<int, Font>();

        private static readonly StringFormat CenteredFormat = new StringFormat(StringFormatFlags.NoClip)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.None
        };

        // ---- Verified Font Awesome 6.7.2 Free Solid codepoints ----
        public const string Fax = "\uF1AC";
        public const string Inbox = "\uF01C";
        public const string Gauge = "\uF624";
        public const string Users = "\uF0C0";
        public const string User = "\uF007";
        public const string UserTie = "\uF508";
        public const string Handshake = "\uF2B5";
        public const string PeopleArrows = "\uE068";
        public const string Building = "\uF1AD";
        public const string Gear = "\uF013";
        public const string ChartColumn = "\uE0E3";
        public const string ClipboardList = "\uF46D";
        public const string Bell = "\uF0F3";
        public const string ImageIcon = "\uF03E";
        public const string MagnifyingGlass = "\uF002";
        public const string Filter = "\uF0B0";
        public const string Sliders = "\uF1DE";
        public const string CircleXmark = "\uF057";
        public const string FilterCircleXmark = "\uE17B";
        public const string RightToBracket = "\uF2F6";
        public const string RightFromBracket = "\uF2F5";
        public const string Bars = "\uF0C9";
        public const string AnglesRight = "\uF101";
        public const string AnglesLeft = "\uF100";
        public const string CalendarCheck = "\uF274";
        public const string CalendarDays = "\uF073";
        public const string BoxArchive = "\uF187";
        public const string TrashCan = "\uF2ED";
        public const string FileWord = "\uF1C2";
        public const string FileExport = "\uF56E";
        public const string Print = "\uF02F";
        public const string Database = "\uF1C0";
        public const string Plus = "\u002B";
        public const string ArrowsRotate = "\uF021";
        public const string RotateLeft = "\uF2EA";
        public const string PaperPlane = "\uF1D8";
        public const string PenToSquare = "\uF044";
        public const string Eye = "\uF06E";
        public const string EyeSlash = "\uF070";
        public const string FloppyDisk = "\uF0C7";
        public const string Key = "\uF084";
        public const string Xmark = "\uF00D";
        public const string Download = "\uF019";
        public const string Upload = "\uF093";
        public const string Paperclip = "\uF0C6";
        public const string FolderOpen = "\uF07C";
        public const string ArrowRightArrowLeft = "\uF0EC";
        public const string ChevronLeft = "\uF053";
        public const string ChevronRight = "\uF054";
        public const string ChevronDown = "\uF078";
        public const string UserPen = "\uF4FF";
        public const string UserPlus = "\uF234";
        public const string Ban = "\uF05E";
        public const string PowerOff = "\uF011";
        public const string Clock = "\uF017";
        public const string LayerGroup = "\uF5FD";
        public const string Check = "\uF00C";
        public const string CircleCheck = "\uF058";
        public const string Play = "\uF04B";
        public const string UpRightFromSquare = "\uF35D";
        public const string Eraser = "\uF12D";

        public static bool IsLoaded
        {
            get
            {
                EnsureLoaded();
                return _fontFamily != null;
            }
        }

        public static Font GetFont(float sizePt)
        {
            EnsureLoaded();
            var tenths = Math.Max(60, (int)Math.Round(sizePt * 10f));
            return FontCache.GetOrAdd(tenths, key =>
            {
                var pt = key / 10f;
                return _fontFamily != null
                    ? new Font(_fontFamily, pt, FontStyle.Regular, GraphicsUnit.Point)
                    : new Font("Segoe UI Symbol", pt, FontStyle.Regular, GraphicsUnit.Point);
            });
        }

        public static void DrawGlyph(Graphics g, string glyph, float sizePt, Rectangle bounds, Color color)
        {
            if (string.IsNullOrEmpty(glyph) || bounds.Width <= 0 || bounds.Height <= 0)
                return;

            var prevHint = g.TextRenderingHint;
            var prevSmooth = g.SmoothingMode;
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var font = GetFont(sizePt);
                using var brush = new SolidBrush(color);
                g.DrawString(glyph, font, brush, bounds, CenteredFormat);
            }
            finally
            {
                g.TextRenderingHint = prevHint;
                g.SmoothingMode = prevSmooth;
            }
        }

        public static Bitmap CreateBitmap(string glyph, int sizePx, float fontSizePt, Color color)
        {
            var bmp = new Bitmap(sizePx, sizePx);
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.Transparent);
            DrawGlyph(g, glyph, fontSizePt, new Rectangle(0, 0, sizePx, sizePx), color);
            return bmp;
        }

        private static void EnsureLoaded()
        {
            if (_fontFamily != null)
                return;

            lock (InitLock)
            {
                if (_fontFamily != null)
                    return;

                try
                {
                    var asm = typeof(UiIcons).Assembly;
                    using Stream? stream = asm.GetManifestResourceStream(ResourceName);
                    if (stream != null)
                    {
                        using var ms = new MemoryStream();
                        stream.CopyTo(ms);
                        var bytes = ms.ToArray();
                        var ptr = Marshal.AllocCoTaskMem(bytes.Length);
                        Marshal.Copy(bytes, 0, ptr, bytes.Length);
                        _fontCollection = new PrivateFontCollection();
                        _fontCollection.AddMemoryFont(ptr, bytes.Length);
                        Marshal.FreeCoTaskMem(ptr);

                        if (_fontCollection.Families.Length > 0)
                            _fontFamily = _fontCollection.Families[0];
                    }
                }
                catch
                {
                    // Fall back gracefully if the embedded font cannot be loaded.
                    _fontFamily = null;
                }
            }
        }
    }
}
