using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FaxTracker.Core.Models;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace FaxTracker.Core.Documents
{
    public enum ExportFormat
    {
        Word,
        Pdf
    }

    public sealed class PrintService
    {
        private readonly Func<IWordAutomation> _wordFactory;
        private readonly Func<TemplateType, CancellationToken, Task<byte[]>> _templateLoader;
        private readonly Func<CancellationToken, Task<byte[]?>> _logoLoader;
        private readonly Func<int, Stream, CancellationToken, Task> _attachmentLoader;

        public PrintService(
            Func<IWordAutomation> wordFactory,
            Func<TemplateType, CancellationToken, Task<byte[]>> templateLoader,
            Func<CancellationToken, Task<byte[]?>> logoLoader,
            Func<int, Stream, CancellationToken, Task> attachmentLoader)
        {
            _wordFactory = wordFactory ?? throw new ArgumentNullException(nameof(wordFactory));
            _templateLoader = templateLoader ?? throw new ArgumentNullException(nameof(templateLoader));
            _logoLoader = logoLoader ?? throw new ArgumentNullException(nameof(logoLoader));
            _attachmentLoader = attachmentLoader ?? throw new ArgumentNullException(nameof(attachmentLoader));
        }

        public async Task ExportAsync(
            IReadOnlyList<FaxDetails> faxes,
            TemplateType type,
            ExportFormat format,
            string targetPath,
            IProgress<int>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (faxes == null || faxes.Count == 0)
                throw new ArgumentException("لا توجد فاكسات للتصدير.", nameof(faxes));
            if (string.IsNullOrWhiteSpace(targetPath))
                throw new ArgumentException("مسار الحفظ مطلوب.", nameof(targetPath));

            if (format == ExportFormat.Word)
            {
                await ExportSingleWordAsync(faxes[0], type, targetPath, cancellationToken).ConfigureAwait(false);
                progress?.Report(100);
                return;
            }

            var tempDir = CreateTempDir();
            try
            {
                var templateBytes = await _templateLoader(type, cancellationToken).ConfigureAwait(false);
                var logoBytes = await _logoLoader(cancellationToken).ConfigureAwait(false);

                using var word = _wordFactory();
                using var merged = new PdfDocument();

                for (var i = 0; i < faxes.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var faxPdf = await BuildFaxPdfFileAsync(faxes[i], type, templateBytes, logoBytes, word, tempDir, i, cancellationToken).ConfigureAwait(false);
                    using (var imported = PdfReader.Open(faxPdf, PdfDocumentOpenMode.Import))
                    {
                        for (var p = 0; p < imported.PageCount; p++)
                            merged.AddPage(imported.Pages[p]);
                    }

                    progress?.Report((int)Math.Round((i + 1) * 100.0 / faxes.Count));
                }

                merged.Save(targetPath);
            }
            finally
            {
                CleanupTempDir(tempDir);
            }
        }

        public async Task PrintAsync(
            IReadOnlyList<FaxDetails> faxes,
            TemplateType type,
            string? printerName,
            IProgress<int>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (faxes == null || faxes.Count == 0)
                throw new ArgumentException("لا توجد فاكسات للطباعة.", nameof(faxes));

            var tempDir = CreateTempDir();
            try
            {
                var templateBytes = await _templateLoader(type, cancellationToken).ConfigureAwait(false);
                var logoBytes = await _logoLoader(cancellationToken).ConfigureAwait(false);

                using var word = _wordFactory();
                for (var i = 0; i < faxes.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var fax = faxes[i];

                    var docxPath = Path.Combine(tempDir, $"fax_{i}.docx");
                    WriteFilledDocx(docxPath, fax, templateBytes, logoBytes);

                    if (type == TemplateType.Fax && fax.Attachments.Count > 0)
                    {
                        // Render the template, then add every attachment page after it.
                        var templatePdfPath = Path.Combine(tempDir, $"tpl_{i}.pdf");
                        var combinedPdfPath = Path.Combine(tempDir, $"print_{i}.pdf");
                        await word.ToPdfAsync(docxPath, templatePdfPath, cancellationToken).ConfigureAwait(false);

                        using (var combined = new PdfDocument())
                        {
                            using (var tplStream = File.OpenRead(templatePdfPath))
                            {
                                PdfTools.AppendPdfPages(combined, tplStream);
                            }

                            await AppendAttachmentPagesAsync(combined, fax, cancellationToken).ConfigureAwait(false);
                            combined.Save(combinedPdfPath);
                        }

                        await word.PrintAsync(combinedPdfPath, printerName, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await word.PrintAsync(docxPath, printerName, cancellationToken).ConfigureAwait(false);
                    }

                    progress?.Report((int)Math.Round((i + 1) * 100.0 / faxes.Count));
                }
            }
            finally
            {
                CleanupTempDir(tempDir);
            }
        }

        private async Task ExportSingleWordAsync(
            FaxDetails fax,
            TemplateType type,
            string targetPath,
            CancellationToken cancellationToken)
        {
            var templateBytes = await _templateLoader(type, cancellationToken).ConfigureAwait(false);
            var logoBytes = await _logoLoader(cancellationToken).ConfigureAwait(false);

            WriteFilledDocx(targetPath, fax, templateBytes, logoBytes);

            if (type == TemplateType.Fax && fax.Attachments.Count > 0)
            {
                var images = await LoadAttachmentImagesAsync(fax, cancellationToken).ConfigureAwait(false);
                if (images.Count > 0)
                {
                    using var fs = File.Open(targetPath, FileMode.Open, FileAccess.ReadWrite);
                    TemplateFiller.AppendImages(fs, images);
                }
            }
        }

        private async Task<string> BuildFaxPdfFileAsync(
            FaxDetails fax,
            TemplateType type,
            byte[] templateBytes,
            byte[]? logoBytes,
            IWordAutomation word,
            string tempDir,
            int index,
            CancellationToken cancellationToken)
        {
            var docxPath = Path.Combine(tempDir, $"doc_{index}.docx");
            var templatePdfPath = Path.Combine(tempDir, $"tpl_{index}.pdf");
            var combinedPdfPath = Path.Combine(tempDir, $"full_{index}.pdf");

            WriteFilledDocx(docxPath, fax, templateBytes, logoBytes);
            await word.ToPdfAsync(docxPath, templatePdfPath, cancellationToken).ConfigureAwait(false);

            if (type == TemplateType.Presentation || fax.Attachments.Count == 0)
                return templatePdfPath;

            using var combined = new PdfDocument();
            using (var tplStream = File.OpenRead(templatePdfPath))
            {
                PdfTools.AppendPdfPages(combined, tplStream);
            }

            await AppendAttachmentPagesAsync(combined, fax, cancellationToken).ConfigureAwait(false);
            combined.Save(combinedPdfPath);
            return combinedPdfPath;
        }

        private async Task AppendAttachmentPagesAsync(PdfDocument target, FaxDetails fax, CancellationToken cancellationToken)
        {
            foreach (var att in fax.Attachments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var ms = new MemoryStream();
                await _attachmentLoader(att.Id, ms, cancellationToken).ConfigureAwait(false);
                ms.Position = 0;

                if (string.Equals(att.Type, "application/pdf", StringComparison.OrdinalIgnoreCase))
                    PdfTools.AppendPdfPages(target, ms);
                else
                    PdfTools.AppendImageAsPage(target, ms);
            }
        }

        private async Task<List<byte[]>> LoadAttachmentImagesAsync(FaxDetails fax, CancellationToken cancellationToken)
        {
            var images = new List<byte[]>();
            foreach (var att in fax.Attachments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.Equals(att.Type, "application/pdf", StringComparison.OrdinalIgnoreCase))
                {
                    using var ms = new MemoryStream();
                    await _attachmentLoader(att.Id, ms, cancellationToken).ConfigureAwait(false);
                    images.Add(ms.ToArray());
                }
            }
            return images;
        }

        private static void WriteFilledDocx(string path, FaxDetails fax, byte[] templateBytes, byte[]? logoBytes)
        {
            using var ms = new MemoryStream();
            ms.Write(templateBytes, 0, templateBytes.Length);
            ms.Position = 0;

            var values = BuildValues(fax);
            TemplateFiller.Fill(ms, values, logoBytes);
            File.WriteAllBytes(path, ms.ToArray());
        }

        public static IReadOnlyDictionary<string, string> BuildValues(FaxDetails fax)
        {
            var delivered = fax.Recipients.Where(r => r.ReceivedAt.HasValue).ToList();
            var branches = string.Join("، ", fax.Recipients.Select(r => r.BranchName));
            var receivers = string.Join("، ", delivered.Select(r => r.ReceiverName).Where(n => !string.IsNullOrWhiteSpace(n)));
            var receivedTimes = string.Join("، ", delivered.Select(r => r.ReceivedAt!.Value.ToString("yyyy-MM-dd HH:mm")));

            return new Dictionary<string, string>
            {
                ["RegistryNo"] = fax.RegistryNo,
                ["Subject"] = fax.Subject,
                ["Source"] = fax.SourceName,
                ["Branches"] = branches,
                ["CreatedAt"] = fax.CreatedAt.ToString("yyyy-MM-dd HH:mm"),
                ["Receiver"] = receivers,
                ["ReceivedAt"] = receivedTimes,
                ["HeadEndorsement"] = fax.HeadEndorsement ?? string.Empty,
                ["DeputyEndorsement"] = fax.DeputyEndorsement ?? string.Empty,
                ["Presenter"] = fax.Presentation?.Presenter ?? string.Empty,
                ["ScheduledAt"] = fax.Presentation?.ScheduledAt.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,
                ["Notes"] = fax.Presentation?.Notes ?? string.Empty
            };
        }

        private static string CreateTempDir()
        {
            var dir = Path.Combine(Path.GetTempPath(), "fax_print_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void CleanupTempDir(string dir)
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch
            {
                // Best effort cleanup.
            }
        }
    }
}
