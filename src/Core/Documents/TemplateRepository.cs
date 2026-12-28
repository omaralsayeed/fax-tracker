using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Documents
{
    public enum TemplateType
    {
        Fax,
        Presentation
    }

    public sealed class TemplateRepository
    {
        private readonly Db _db;
        private readonly AuditRepository _audit;
        private readonly string _templatesFolder;

        public TemplateRepository(Db db, AuditRepository audit, string? templatesFolder = null)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
            _templatesFolder = templatesFolder ?? Path.Combine(AppContext.BaseDirectory, "templates");
        }

        public async Task<byte[]> GetAsync(TemplateType type, CancellationToken cancellationToken = default)
        {
            var key = ToDbKey(type);
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var bytes = await conn.ExecuteScalarAsync<byte[]?>(
                new CommandDefinition(
                    "SELECT `file` FROM templates WHERE `type` = @key;",
                    new { key },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (bytes != null && bytes.Length > 0)
                return bytes;

            return GetDefaultBytes(type);
        }

        public async Task SaveAsync(TemplateType type, byte[] docxBytes, CancellationToken cancellationToken = default)
        {
            if (docxBytes == null || docxBytes.Length == 0)
                throw new ArgumentException("ملف القالب فارغ.", nameof(docxBytes));

            var key = ToDbKey(type);
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"INSERT INTO templates (`type`, `file`, updated_at)
                      VALUES (@key, @file, NOW())
                      ON DUPLICATE KEY UPDATE `file` = @file, updated_at = NOW();",
                    new { key, file = docxBytes },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "template",
                null,
                new { type = key, size = docxBytes.Length },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public Task ResetAsync(TemplateType type, CancellationToken cancellationToken = default)
        {
            return SaveAsync(type, GetDefaultBytes(type), cancellationToken);
        }

        public byte[] GetDefaultBytes(TemplateType type) => ReadDefaultBytes(type, _templatesFolder);

        public static byte[] ReadDefaultBytes(TemplateType type, string? templatesFolder = null)
        {
            var fileName = type == TemplateType.Fax ? "fax.docx" : "presentation.docx";
            var folder = string.IsNullOrWhiteSpace(templatesFolder)
                ? Path.Combine(AppContext.BaseDirectory, "templates")
                : templatesFolder;
            var path = Path.Combine(folder, fileName);
            if (File.Exists(path))
                return File.ReadAllBytes(path);

            return BuildFallbackTemplate(type);
        }

        private static string ToDbKey(TemplateType type) => type switch
        {
            TemplateType.Fax => "fax",
            TemplateType.Presentation => "presentation",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        public static byte[] BuildFallbackTemplate(TemplateType type)
        {
            using var ms = new MemoryStream();
            using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
            {
                var mainPart = doc.AddMainDocumentPart();
                var body = new Body();
                mainPart.Document = new Document(body);

                body.AppendChild(CreateRtlParagraph("{{Logo}}", bold: false));
                body.AppendChild(CreateRtlParagraph(
                    type == TemplateType.Fax ? "بيان فاكس وارد — {{RegistryNo}}" : "عرض شخصي — {{RegistryNo}}",
                    bold: true));

                var table = new Table(new TableProperties(
                    new TableBorders(
                        new TopBorder { Val = BorderValues.Single, Size = 6 },
                        new BottomBorder { Val = BorderValues.Single, Size = 6 },
                        new LeftBorder { Val = BorderValues.Single, Size = 6 },
                        new RightBorder { Val = BorderValues.Single, Size = 6 },
                        new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4 },
                        new InsideVerticalBorder { Val = BorderValues.Single, Size = 4 }),
                    new BiDiVisual()));

                if (type == TemplateType.Fax)
                {
                    AddRow(table, "رقم القيد", "{{RegistryNo}}");
                    AddRow(table, "الموضوع", "{{Subject}}");
                    AddRow(table, "جهة الوارد", "{{Source}}");
                    AddRow(table, "الأفرع المعنية", "{{Branches}}");
                    AddRow(table, "تاريخ التسجيل", "{{CreatedAt}}");
                    AddRow(table, "المستلم", "{{Receiver}}");
                    AddRow(table, "تاريخ الاستلام", "{{ReceivedAt}}");
                    AddRow(table, "تأشيرة رئيس الشعبة", "{{HeadEndorsement}}");
                    AddRow(table, "تأشيرة نائب رئيس الشعبة", "{{DeputyEndorsement}}");
                }
                else
                {
                    AddRow(table, "رقم القيد", "{{RegistryNo}}");
                    AddRow(table, "الموضوع", "{{Subject}}");
                    AddRow(table, "جهة الوارد", "{{Source}}");
                    AddRow(table, "القائم بالعرض", "{{Presenter}}");
                    AddRow(table, "موعد العرض", "{{ScheduledAt}}");
                    AddRow(table, "ملاحظات", "{{Notes}}");
                }

                body.AppendChild(table);
                mainPart.Document.Save();
            }

            return ms.ToArray();
        }

        private static void AddRow(Table table, string label, string placeholder)
        {
            table.AppendChild(new TableRow(
                new TableCell(CreateRtlParagraph(label, bold: true)),
                new TableCell(CreateRtlParagraph(placeholder, bold: false))));
        }

        private static Paragraph CreateRtlParagraph(string text, bool bold)
        {
            var rPr = new RunProperties(new RightToLeftText());
            if (bold)
                rPr.AppendChild(new Bold());

            return new Paragraph(
                new ParagraphProperties(new BiDi()),
                new Run(rPr, new Text(text)));
        }
    }
}
