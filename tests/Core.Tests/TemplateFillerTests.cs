using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using FaxTracker.Core.Documents;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class TemplateFillerTests
    {
        [Fact]
        public void SplitRuns_AreReplaced()
        {
            using var ms = CreateDocWithParagraphs(body =>
            {
                body.AppendChild(new Paragraph(
                    new Run(new Text("{{Sub")),
                    new Run(new Text("ject}}"))));
            });

            TemplateFiller.Fill(ms, new Dictionary<string, string> { ["Subject"] = "موضوع مهم" }, null);

            ms.Position = 0;
            using var doc = WordprocessingDocument.Open(ms, false);
            var text = doc.MainDocumentPart!.Document!.Body!.InnerText;
            Assert.Equal("موضوع مهم", text);
        }

        [Fact]
        public void PlaceholderInHeaderAndTable_Replaced()
        {
            using var ms = new MemoryStream();
            using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
            {
                var mainPart = doc.AddMainDocumentPart();
                var headerPart = mainPart.AddNewPart<HeaderPart>();
                headerPart.Header = new Header(new Paragraph(new Run(new Text("Header: {{RegistryNo}}"))));
                headerPart.Header.Save();

                var headerId = mainPart.GetIdOfPart(headerPart);
                var table = new Table(new TableRow(new TableCell(new Paragraph(new Run(new Text("{{Source}}"))))));
                var secProps = new SectionProperties(new HeaderReference { Type = HeaderFooterValues.Default, Id = headerId });
                mainPart.Document = new Document(new Body(table, secProps));
                mainPart.Document.Save();
            }

            ms.Position = 0;
            TemplateFiller.Fill(ms, new Dictionary<string, string>
            {
                ["RegistryNo"] = "2026-12-26-1",
                ["Source"] = "الأمانة العامة"
            }, null);

            ms.Position = 0;
            using var result = WordprocessingDocument.Open(ms, false);
            var headerText = result.MainDocumentPart!.HeaderParts.Single().Header!.InnerText;
            var tableText = result.MainDocumentPart.Document!.Body!.Descendants<Table>().Single().InnerText;

            Assert.Equal("Header: 2026-12-26-1", headerText);
            Assert.Equal("الأمانة العامة", tableText);
        }

        [Fact]
        public void EmptyValue_LeavesBlank()
        {
            using var ms = CreateDocWithParagraphs(body =>
            {
                body.AppendChild(new Paragraph(new Run(new Text("تأشيرة: {{HeadEndorsement}}"))));
            });

            TemplateFiller.Fill(ms, new Dictionary<string, string> { ["HeadEndorsement"] = "" }, null);

            ms.Position = 0;
            using var doc = WordprocessingDocument.Open(ms, false);
            Assert.Equal("تأشيرة: ", doc.MainDocumentPart!.Document!.Body!.InnerText);
        }

        [Fact]
        public void UnknownPlaceholder_IsRemoved()
        {
            using var ms = CreateDocWithParagraphs(body =>
            {
                body.AppendChild(new Paragraph(new Run(new Text("قبل {{UnknownKey}} بعد"))));
            });

            TemplateFiller.Fill(ms, new Dictionary<string, string>(), null);

            ms.Position = 0;
            using var doc = WordprocessingDocument.Open(ms, false);
            Assert.Equal("قبل  بعد", doc.MainDocumentPart!.Document!.Body!.InnerText);
        }

        [Fact]
        public void ArabicValue_KeepsRtlRunProperties()
        {
            using var ms = CreateDocWithParagraphs(body =>
            {
                var rPr = new RunProperties(new RightToLeftText(), new Bold());
                body.AppendChild(new Paragraph(
                    new ParagraphProperties(new BiDi()),
                    new Run(rPr, new Text("{{Subject}}"))));
            });

            TemplateFiller.Fill(ms, new Dictionary<string, string> { ["Subject"] = "تقرير المتابعة" }, null);

            ms.Position = 0;
            using var doc = WordprocessingDocument.Open(ms, false);
            var run = doc.MainDocumentPart!.Document!.Body!.Descendants<Run>().Single();
            Assert.NotNull(run.RunProperties?.GetFirstChild<RightToLeftText>());
            Assert.NotNull(run.RunProperties?.GetFirstChild<Bold>());
            Assert.Equal("تقرير المتابعة", run.InnerText);
        }

        [Fact]
        public void MultilineValue_CreatesWordBreaks()
        {
            using var ms = CreateDocWithParagraphs(body =>
            {
                body.AppendChild(new Paragraph(new Run(new Text("{{Notes}}"))));
            });

            TemplateFiller.Fill(ms, new Dictionary<string, string> { ["Notes"] = "سطر 1\nسطر 2" }, null);

            ms.Position = 0;
            using var doc = WordprocessingDocument.Open(ms, false);
            var breaks = doc.MainDocumentPart!.Document!.Body!.Descendants<Break>().ToList();
            Assert.Single(breaks);
        }

        private static MemoryStream CreateDocWithParagraphs(Action<Body> build)
        {
            var ms = new MemoryStream();
            using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
            {
                var mainPart = doc.AddMainDocumentPart();
                var body = new Body();
                build(body);
                mainPart.Document = new Document(body);
                mainPart.Document.Save();
            }

            ms.Position = 0;
            return ms;
        }
    }
}
