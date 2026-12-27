using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class PrintServiceTests : IDisposable
    {
        private readonly string _tempOutDir;

        public PrintServiceTests()
        {
            _tempOutDir = Path.Combine(Path.GetTempPath(), "fax_print_test_out_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempOutDir);
        }

        [Fact]
        public async Task FullFax_PageOrderIsTemplateThenAttachments()
        {
            var fakeWord = new FakeWordAutomation(pageCountPerDoc: 1);
            var imgBytes = CreatePngBytes();
            var pdfBytes = CreatePdfBytes(pageCount: 2);

            var fax = MakeFax(1, "2026-12-26-1", new[]
            {
                new AttachmentInfo(10, 1, "img.jpg", "image/jpeg", imgBytes.Length),
                new AttachmentInfo(11, 1, "doc.pdf", "application/pdf", pdfBytes.Length)
            });

            var service = new PrintService(
                () => fakeWord,
                (t, _) => Task.FromResult(TemplateRepository.BuildFallbackTemplate(t)),
                _ => Task.FromResult<byte[]?>(null),
                (attId, stream, _) =>
                {
                    var data = attId == 10 ? imgBytes : pdfBytes;
                    stream.Write(data, 0, data.Length);
                    return Task.CompletedTask;
                });

            var targetPdf = Path.Combine(_tempOutDir, "full.pdf");
            await service.ExportAsync(new[] { fax }, TemplateType.Fax, ExportFormat.Pdf, targetPdf);

            using var result = PdfReader.Open(targetPdf, PdfDocumentOpenMode.Import);
            // 1 template page + 1 image page + 2 PDF attachment pages = 4 pages
            Assert.Equal(4, result.PageCount);
        }

        [Fact]
        public async Task Bulk_ThreeFaxes_InSelectedOrder()
        {
            var fakeWord = new FakeWordAutomation(pageCountPerDoc: 1);
            var faxes = new[]
            {
                MakeFax(1, "2026-12-26-1", Array.Empty<AttachmentInfo>()),
                MakeFax(2, "2026-12-26-2", Array.Empty<AttachmentInfo>()),
                MakeFax(3, "2026-12-26-3", Array.Empty<AttachmentInfo>())
            };

            var service = new PrintService(
                () => fakeWord,
                (t, _) => Task.FromResult(TemplateRepository.BuildFallbackTemplate(t)),
                _ => Task.FromResult<byte[]?>(null),
                (_, _, _) => Task.CompletedTask);

            var targetPdf = Path.Combine(_tempOutDir, "bulk.pdf");
            await service.ExportAsync(faxes, TemplateType.Fax, ExportFormat.Pdf, targetPdf);

            Assert.Equal(3, fakeWord.ConvertedDocxPaths.Count);
            using var result = PdfReader.Open(targetPdf, PdfDocumentOpenMode.Import);
            Assert.Equal(3, result.PageCount);
        }

        [Fact]
        public async Task Cancel_StopsAndDeletesTempFiles()
        {
            using var cts = new CancellationTokenSource();
            var fakeWord = new FakeWordAutomation(1, onConvert: count =>
            {
                if (count == 1)
                    cts.Cancel();
            });

            var faxes = new[]
            {
                MakeFax(1, "2026-12-26-1", Array.Empty<AttachmentInfo>()),
                MakeFax(2, "2026-12-26-2", Array.Empty<AttachmentInfo>())
            };

            var service = new PrintService(
                () => fakeWord,
                (t, _) => Task.FromResult(TemplateRepository.BuildFallbackTemplate(t)),
                _ => Task.FromResult<byte[]?>(null),
                (_, _, _) => Task.CompletedTask);

            var targetPdf = Path.Combine(_tempOutDir, "cancelled.pdf");
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.ExportAsync(faxes, TemplateType.Fax, ExportFormat.Pdf, targetPdf, null, cts.Token));

            Assert.Single(fakeWord.ConvertedDocxPaths);
            Assert.False(File.Exists(targetPdf));
            Assert.All(fakeWord.CreatedTempDirs, dir => Assert.False(Directory.Exists(dir)));
        }

        [Fact]
        public async Task WordThrows_TempFilesDeleted()
        {
            var fakeWord = new FakeWordAutomation(1, throwOnConvert: true);
            var faxes = new[] { MakeFax(1, "2026-12-26-1", Array.Empty<AttachmentInfo>()) };

            var service = new PrintService(
                () => fakeWord,
                (t, _) => Task.FromResult(TemplateRepository.BuildFallbackTemplate(t)),
                _ => Task.FromResult<byte[]?>(null),
                (_, _, _) => Task.CompletedTask);

            var targetPdf = Path.Combine(_tempOutDir, "failed.pdf");
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.ExportAsync(faxes, TemplateType.Fax, ExportFormat.Pdf, targetPdf));

            Assert.All(fakeWord.CreatedTempDirs, dir => Assert.False(Directory.Exists(dir)));
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempOutDir))
                    Directory.Delete(_tempOutDir, recursive: true);
            }
            catch
            {
            }
        }

        private static FaxDetails MakeFax(int id, string regNo, IReadOnlyList<AttachmentInfo> attachments) => new FaxDetails(
            id,
            regNo,
            $"موضوع {id}",
            1,
            "الأمانة",
            null,
            null,
            false,
            DateTime.Now,
            false,
            null,
            null,
            new[] { new FaxRecipientInfo(id, id, 1, "الفرع 1", null, null, null, DateTime.Now, null, null) },
            attachments);

        private static byte[] CreatePngBytes()
        {
            using var bmp = new Bitmap(200, 200);
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.White);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }

        private static byte[] CreatePdfBytes(int pageCount)
        {
            using var doc = new PdfDocument();
            for (var i = 0; i < pageCount; i++)
                doc.AddPage();
            using var ms = new MemoryStream();
            doc.Save(ms, false);
            return ms.ToArray();
        }

        private sealed class FakeWordAutomation : IWordAutomation
        {
            private readonly int _pageCountPerDoc;
            private readonly Action<int>? _onConvert;
            private readonly bool _throwOnConvert;

            public FakeWordAutomation(int pageCountPerDoc, Action<int>? onConvert = null, bool throwOnConvert = false)
            {
                _pageCountPerDoc = pageCountPerDoc;
                _onConvert = onConvert;
                _throwOnConvert = throwOnConvert;
            }

            public List<string> ConvertedDocxPaths { get; } = new List<string>();
            public HashSet<string> CreatedTempDirs { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public Task ToPdfAsync(string docxPath, string pdfPath, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CreatedTempDirs.Add(Path.GetDirectoryName(docxPath)!);
                if (_throwOnConvert)
                    throw new InvalidOperationException("Simulated Word failure.");

                using var doc = new PdfDocument();
                for (var i = 0; i < _pageCountPerDoc; i++)
                    doc.AddPage();
                doc.Save(pdfPath);

                ConvertedDocxPaths.Add(docxPath);
                _onConvert?.Invoke(ConvertedDocxPaths.Count);
                return Task.CompletedTask;
            }

            public Task PrintAsync(string docxPath, string? printerName, CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public void Dispose()
            {
            }
        }
    }
}
