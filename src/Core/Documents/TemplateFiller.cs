using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace FaxTracker.Core.Documents
{
    public static class TemplateFiller
    {
        private static readonly Regex PlaceholderRegex = new Regex(@"\{\{([A-Za-z0-9_]+)\}\}", RegexOptions.Compiled);

        public static void Fill(Stream docx, IReadOnlyDictionary<string, string> values, byte[]? logo)
        {
            if (docx == null)
                throw new ArgumentNullException(nameof(docx));
            if (values == null)
                throw new ArgumentNullException(nameof(values));

            using var doc = WordprocessingDocument.Open(docx, isEditable: true);
            var mainPart = doc.MainDocumentPart
                ?? throw new InvalidOperationException("ملف القالب غير صالح (لا يحتوي على محتوى رئيسي).");

            if (mainPart.Document != null)
            {
                ProcessContainer(mainPart, mainPart.Document, values, logo);
                mainPart.Document.Save();
            }

            foreach (var headerPart in mainPart.HeaderParts)
            {
                if (headerPart.Header != null)
                {
                    ProcessContainer(headerPart, headerPart.Header, values, logo);
                    headerPart.Header.Save();
                }
            }

            foreach (var footerPart in mainPart.FooterParts)
            {
                if (footerPart.Footer != null)
                {
                    ProcessContainer(footerPart, footerPart.Footer, values, logo);
                    footerPart.Footer.Save();
                }
            }
        }

        public static void AppendImages(Stream docx, IEnumerable<byte[]> images)
        {
            if (docx == null)
                throw new ArgumentNullException(nameof(docx));
            if (images == null)
                return;

            using var doc = WordprocessingDocument.Open(docx, isEditable: true);
            var mainPart = doc.MainDocumentPart
                ?? throw new InvalidOperationException("ملف المستند غير صالح.");
            var body = mainPart.Document?.Body
                ?? throw new InvalidOperationException("ملف المستند لا يحتوي على جسم.");

            var docPrId = 1000u;
            foreach (var imgBytes in images)
            {
                if (imgBytes == null || imgBytes.Length == 0)
                    continue;

                var pageBreakPara = new Paragraph(new Run(new Break { Type = BreakValues.Page }));
                body.AppendChild(pageBreakPara);

                var drawing = CreateImageDrawing(mainPart, imgBytes, maxWidthInches: 6.5, docPrId++);
                body.AppendChild(new Paragraph(new Run(drawing)));
            }

            mainPart.Document!.Save();
        }

        private static void ProcessContainer(
            OpenXmlPart part,
            OpenXmlElement root,
            IReadOnlyDictionary<string, string> values,
            byte[]? logo)
        {
            // Descendants<Paragraph>() covers body, tables, and w:txbxContent text boxes.
            var paragraphs = root.Descendants<Paragraph>().ToList();
            var docPrId = 1u;

            foreach (var paragraph in paragraphs)
            {
                ProcessParagraph(part, paragraph, values, logo, ref docPrId);
            }
        }

        private static void ProcessParagraph(
            OpenXmlPart part,
            Paragraph paragraph,
            IReadOnlyDictionary<string, string> values,
            byte[]? logo,
            ref uint docPrId)
        {
            var runs = paragraph.Elements<Run>().ToList();
            if (runs.Count == 0)
                return;

            var fullText = string.Concat(runs.Select(GetRunText));
            if (!fullText.Contains("{{"))
                return;

            var matches = PlaceholderRegex.Matches(fullText);
            if (matches.Count == 0)
                return;

            // Map each character index in fullText to the RunProperties of the run it came from.
            var charProps = new List<RunProperties?>(fullText.Length);
            foreach (var run in runs)
            {
                var rPr = run.RunProperties;
                var textLen = GetRunText(run).Length;
                for (var i = 0; i < textLen; i++)
                    charProps.Add(rPr);
            }

            // Preserve paragraph properties and remove old runs.
            foreach (var run in runs)
                run.Remove();

            var cursor = 0;
            foreach (Match match in matches)
            {
                if (match.Index > cursor)
                {
                    var prefix = fullText.Substring(cursor, match.Index - cursor);
                    var prefixProps = CloneProps(charProps, cursor);
                    AppendTextRun(paragraph, prefix, prefixProps);
                }

                var key = match.Groups[1].Value;
                var templateProps = CloneProps(charProps, match.Index);

                if (string.Equals(key, "Logo", StringComparison.Ordinal))
                {
                    if (logo != null && logo.Length > 0)
                    {
                        var drawing = CreateImageDrawing(part, logo, maxWidthInches: 1.4, docPrId++);
                        var imgRun = new Run();
                        if (templateProps != null)
                            imgRun.AppendChild((RunProperties)templateProps.CloneNode(true));
                        imgRun.AppendChild(drawing);
                        paragraph.AppendChild(imgRun);
                    }
                }
                else
                {
                    var replacement = values.TryGetValue(key, out var val) ? (val ?? string.Empty) : string.Empty;
                    if (replacement.Length > 0)
                        AppendTextRun(paragraph, replacement, templateProps);
                }

                cursor = match.Index + match.Length;
            }

            if (cursor < fullText.Length)
            {
                var suffix = fullText.Substring(cursor);
                var suffixProps = CloneProps(charProps, cursor);
                AppendTextRun(paragraph, suffix, suffixProps);
            }
        }

        private static string GetRunText(Run run)
        {
            var sb = new StringBuilder();
            foreach (var child in run.ChildElements)
            {
                if (child is Text t)
                    sb.Append(t.Text);
                else if (child is TabChar)
                    sb.Append('\t');
            }
            return sb.ToString();
        }

        private static RunProperties? CloneProps(List<RunProperties?> charProps, int index)
        {
            if (index < 0 || index >= charProps.Count)
                return null;
            var src = charProps[index];
            return src == null ? null : (RunProperties)src.CloneNode(true);
        }

        private static void AppendTextRun(Paragraph paragraph, string text, RunProperties? props)
        {
            var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = normalized.Split('\n');

            var run = new Run();
            if (props != null)
                run.AppendChild((RunProperties)props.CloneNode(true));

            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                    run.AppendChild(new Break());

                run.AppendChild(new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve });
            }

            paragraph.AppendChild(run);
        }

        private static Drawing CreateImageDrawing(OpenXmlPart part, byte[] imageBytes, double maxWidthInches, uint docPrId)
        {
            var imagePart = part switch
            {
                MainDocumentPart m => m.AddImagePart(ImagePartType.Png),
                HeaderPart h => h.AddImagePart(ImagePartType.Png),
                FooterPart f => f.AddImagePart(ImagePartType.Png),
                _ => throw new InvalidOperationException("Cannot add image to this OpenXmlPart.")
            };

            using (var ms = new MemoryStream(imageBytes))
            {
                imagePart.FeedData(ms);
            }

            var relationshipId = part.GetIdOfPart(imagePart);

            long widthEmu;
            long heightEmu;
            using (var ms = new MemoryStream(imageBytes))
            using (var img = Image.FromStream(ms))
            {
                const long emusPerInch = 914400L;
                var dpiX = img.HorizontalResolution > 0 ? img.HorizontalResolution : 96f;
                var dpiY = img.VerticalResolution > 0 ? img.VerticalResolution : 96f;
                var naturalWidthIn = img.Width / dpiX;
                var naturalHeightIn = img.Height / dpiY;

                var scale = naturalWidthIn > maxWidthInches ? maxWidthInches / naturalWidthIn : 1.0;
                widthEmu = (long)(naturalWidthIn * scale * emusPerInch);
                heightEmu = (long)(naturalHeightIn * scale * emusPerInch);
            }

            return new Drawing(
                new DW.Inline(
                    new DW.Extent { Cx = widthEmu, Cy = heightEmu },
                    new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                    new DW.DocProperties { Id = docPrId, Name = $"Image{docPrId}" },
                    new DW.NonVisualGraphicFrameDrawingProperties(
                        new A.GraphicFrameLocks { NoChangeAspect = true }),
                    new A.Graphic(
                        new A.GraphicData(
                            new PIC.Picture(
                                new PIC.NonVisualPictureProperties(
                                    new PIC.NonVisualDrawingProperties { Id = 0U, Name = $"img{docPrId}.png" },
                                    new PIC.NonVisualPictureDrawingProperties()),
                                new PIC.BlipFill(
                                    new A.Blip { Embed = relationshipId },
                                    new A.Stretch(new A.FillRectangle())),
                                new PIC.ShapeProperties(
                                    new A.Transform2D(
                                        new A.Offset { X = 0L, Y = 0L },
                                        new A.Extents { Cx = widthEmu, Cy = heightEmu }),
                                    new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                        { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
                {
                    DistanceFromTop = 0U,
                    DistanceFromBottom = 0U,
                    DistanceFromLeft = 0U,
                    DistanceFromRight = 0U
                });
        }
    }
}
