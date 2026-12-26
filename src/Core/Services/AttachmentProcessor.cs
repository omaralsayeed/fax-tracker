using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Services
{
    public static class AttachmentProcessor
    {
        public const long MaxFileSizeBytes = 25L * 1024 * 1024; // 25 MB
        public const int MaxImageLongSidePx = 2339; // A4 at 200 DPI
        public const long JpegQuality = 80L;

        private const int ExifOrientationId = 0x0112;

        private static readonly HashSet<string> AllowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".pdf"
        };

        private static readonly ImageCodecInfo JpegCodec = ImageCodecInfo
            .GetImageEncoders()
            .First(c => c.FormatID == ImageFormat.Jpeg.Guid);

        /// <summary>
        /// Prepares a single attachment file (PDF unchanged; image resized to at most 2339 px on longest side
        /// and encoded as JPEG quality 80). For multi-page TIFFs, use <see cref="PrepareFiles"/> to get all pages.
        /// </summary>
        public static PreparedFile Prepare(string path)
        {
            var files = PrepareFiles(path);
            return files[0];
        }

        /// <summary>
        /// Validates and prepares a file for database storage. Multi-page TIFF files are split into one JPEG per page.
        /// </summary>
        public static IReadOnlyList<PreparedFile> PrepareFiles(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("مسار الملف مطلوب.", nameof(path));
            if (!File.Exists(path))
                throw new FileNotFoundException("الملف غير موجود.", path);

            var ext = Path.GetExtension(path);
            if (!AllowedExtensions.Contains(ext))
                throw new InvalidOperationException("نوع الملف غير مدعوم. الأنواع المسموح بها: JPG, PNG, BMP, TIF, PDF.");

            var fileInfo = new FileInfo(path);
            if (fileInfo.Length == 0)
                throw new InvalidOperationException("الملف فارغ.");
            if (fileInfo.Length > MaxFileSizeBytes)
                throw new InvalidOperationException("حجم الملف يتجاوز الحد الأقصى المسموح به (25 ميجابايت).");

            var detectedType = DetectFileType(path);
            ValidateHeaderMatchesExtension(ext, detectedType);

            var baseName = Path.GetFileNameWithoutExtension(path);

            if (detectedType == DetectedType.Pdf)
            {
                var pdfBytes = File.ReadAllBytes(path);
                return new[] { new PreparedFile(Path.GetFileName(path), "application/pdf", pdfBytes) };
            }

            using var image = Image.FromFile(path);

            if (detectedType == DetectedType.Tiff)
            {
                var frameCount = image.GetFrameCount(FrameDimension.Page);
                if (frameCount > 1)
                {
                    var pages = new List<PreparedFile>(frameCount);
                    for (var i = 0; i < frameCount; i++)
                    {
                        image.SelectActiveFrame(FrameDimension.Page, i);
                        var bytes = EncodeResizedJpeg(image);
                        EnsureOutputSize(bytes.Length);
                        pages.Add(new PreparedFile($"{baseName}_p{i + 1}.jpg", "image/jpeg", bytes));
                    }
                    return pages;
                }
            }

            var jpegBytes = EncodeResizedJpeg(image);
            EnsureOutputSize(jpegBytes.Length);
            return new[] { new PreparedFile($"{baseName}.jpg", "image/jpeg", jpegBytes) };
        }

        private static byte[] EncodeResizedJpeg(Image source)
        {
            var targetWidth = source.Width;
            var targetHeight = source.Height;

            var longSide = Math.Max(source.Width, source.Height);
            if (longSide > MaxImageLongSidePx)
            {
                var scale = (double)MaxImageLongSidePx / longSide;
                targetWidth = Math.Max(1, (int)Math.Round(source.Width * scale));
                targetHeight = Math.Max(1, (int)Math.Round(source.Height * scale));
            }

            using var bitmap = new Bitmap(targetWidth, targetHeight);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CompositingQuality = CompositingQuality.HighQuality;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.SmoothingMode = SmoothingMode.HighQuality;
                graphics.Clear(Color.White);
                graphics.DrawImage(source, 0, 0, targetWidth, targetHeight);
            }

            ApplyExifOrientation(source, bitmap);

            using var encoderParams = new EncoderParameters(1);
            encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, JpegQuality);

            using var ms = new MemoryStream();
            bitmap.Save(ms, JpegCodec, encoderParams);
            return ms.ToArray();
        }

        private static void ApplyExifOrientation(Image source, Bitmap target)
        {
            if (Array.IndexOf(source.PropertyIdList, ExifOrientationId) < 0)
                return;

            var prop = source.GetPropertyItem(ExifOrientationId);
            if (prop?.Value == null || prop.Value.Length < 2)
                return;

            var orientation = BitConverter.ToUInt16(prop.Value, 0);
            var flip = orientation switch
            {
                2 => RotateFlipType.RotateNoneFlipX,
                3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX,
                5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone,
                7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone
            };

            if (flip != RotateFlipType.RotateNoneFlipNone)
                target.RotateFlip(flip);
        }

        private static void EnsureOutputSize(long length)
        {
            if (length > MaxFileSizeBytes)
                throw new InvalidOperationException("حجم الصورة بعد المعالجة يتجاوز 25 ميجابايت.");
        }

        private static DetectedType DetectFileType(string path)
        {
            var header = new byte[8];
            int read;
            using (var fs = File.OpenRead(path))
            {
                read = fs.Read(header, 0, header.Length);
            }

            if (read >= 5 &&
                header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46 && header[4] == 0x2D)
                return DetectedType.Pdf;

            if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
                return DetectedType.Jpeg;

            if (read >= 8 &&
                header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
                return DetectedType.Png;

            if (read >= 2 && header[0] == 0x42 && header[1] == 0x4D)
                return DetectedType.Bmp;

            if (read >= 4 &&
                ((header[0] == 0x49 && header[1] == 0x49 && header[2] == 0x2A && header[3] == 0x00) ||
                 (header[0] == 0x4D && header[1] == 0x4D && header[2] == 0x00 && header[3] == 0x2A)))
                return DetectedType.Tiff;

            return DetectedType.Unknown;
        }

        private static void ValidateHeaderMatchesExtension(string extension, DetectedType detected)
        {
            var valid = extension.ToLowerInvariant() switch
            {
                ".pdf" => detected == DetectedType.Pdf,
                ".jpg" or ".jpeg" => detected == DetectedType.Jpeg,
                ".png" => detected == DetectedType.Png,
                ".bmp" => detected == DetectedType.Bmp,
                ".tif" or ".tiff" => detected == DetectedType.Tiff,
                _ => false
            };

            if (!valid)
                throw new InvalidOperationException("محتوى الملف لا يتطابق مع امتداده.");
        }

        private enum DetectedType
        {
            Unknown,
            Pdf,
            Jpeg,
            Png,
            Bmp,
            Tiff
        }
    }
}
