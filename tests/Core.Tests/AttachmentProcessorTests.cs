using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using FaxTracker.Core.Services;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class AttachmentProcessorTests : IDisposable
    {
        private readonly string _tempDir;

        public AttachmentProcessorTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "fax_att_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [Fact]
        public void Prepare_LargeImage_LongSideIs2339()
        {
            var path = Path.Combine(_tempDir, "large.png");
            using (var bmp = new Bitmap(3000, 1500))
            {
                using var g = Graphics.FromImage(bmp);
                g.Clear(Color.White);
                bmp.Save(path, ImageFormat.Png);
            }

            var prepared = AttachmentProcessor.Prepare(path);

            Assert.Equal("image/jpeg", prepared.Type);
            Assert.EndsWith(".jpg", prepared.Name);
            using var ms = new MemoryStream(prepared.Data);
            using var result = Image.FromStream(ms);
            Assert.Equal(2339, Math.Max(result.Width, result.Height));
            Assert.Equal(1170, Math.Min(result.Width, result.Height));
        }

        [Fact]
        public void Prepare_SmallImage_NotUpscaled()
        {
            var path = Path.Combine(_tempDir, "small.bmp");
            using (var bmp = new Bitmap(800, 600))
            {
                using var g = Graphics.FromImage(bmp);
                g.Clear(Color.LightGray);
                bmp.Save(path, ImageFormat.Bmp);
            }

            var prepared = AttachmentProcessor.Prepare(path);

            Assert.Equal("image/jpeg", prepared.Type);
            using var ms = new MemoryStream(prepared.Data);
            using var result = Image.FromStream(ms);
            Assert.Equal(800, result.Width);
            Assert.Equal(600, result.Height);
        }

        [Fact]
        public void Prepare_Over25MB_Throws()
        {
            var path = Path.Combine(_tempDir, "huge.pdf");
            using (var fs = File.Create(path))
            {
                var header = Encoding.ASCII.GetBytes("%PDF-1.4\n");
                fs.Write(header, 0, header.Length);
                fs.SetLength(AttachmentProcessor.MaxFileSizeBytes + 1);
            }

            Assert.Throws<InvalidOperationException>(() => AttachmentProcessor.Prepare(path));
        }

        [Fact]
        public void Prepare_ExeRenamedToPdf_Throws()
        {
            var path = Path.Combine(_tempDir, "fake.pdf");
            File.WriteAllBytes(path, new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00 });

            Assert.Throws<InvalidOperationException>(() => AttachmentProcessor.Prepare(path));
        }

        [Fact]
        public void Prepare_ValidPdf_Unchanged()
        {
            var path = Path.Combine(_tempDir, "doc.pdf");
            var content = Encoding.ASCII.GetBytes("%PDF-1.4\n%test\n%%EOF\n");
            File.WriteAllBytes(path, content);

            var prepared = AttachmentProcessor.Prepare(path);

            Assert.Equal("doc.pdf", prepared.Name);
            Assert.Equal("application/pdf", prepared.Type);
            Assert.Equal(content, prepared.Data);
        }

        [Fact]
        public void PrepareFiles_MultiPageTiff_SplitsIntoOneImagePerPage()
        {
            var path = Path.Combine(_tempDir, "scan.tif");
            var tiffCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Tiff.Guid);

            using (var page1 = new Bitmap(200, 300))
            using (var page2 = new Bitmap(200, 300))
            using (var encoderParams = new EncoderParameters(1))
            {
                encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
                page1.Save(path, tiffCodec, encoderParams);

                encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
                page1.SaveAdd(page2, encoderParams);

                encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.SaveFlag, (long)EncoderValue.Flush);
                page1.SaveAdd(encoderParams);
            }

            var files = AttachmentProcessor.PrepareFiles(path);

            Assert.Equal(2, files.Count);
            Assert.Equal("scan_p1.jpg", files[0].Name);
            Assert.Equal("scan_p2.jpg", files[1].Name);
            Assert.All(files, f => Assert.Equal("image/jpeg", f.Type));
        }

        [Fact]
        public void Prepare_UnsupportedExtension_Throws()
        {
            var path = Path.Combine(_tempDir, "notes.txt");
            File.WriteAllText(path, "hello");

            Assert.Throws<InvalidOperationException>(() => AttachmentProcessor.Prepare(path));
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }
}
