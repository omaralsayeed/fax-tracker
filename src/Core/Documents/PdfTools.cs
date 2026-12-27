using System;
using System.Collections.Generic;
using System.IO;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace FaxTracker.Core.Documents
{
    public static class PdfTools
    {
        public static void MergePdfs(IReadOnlyList<string> inputPdfPaths, string outputPdfPath)
        {
            if (inputPdfPaths == null) throw new ArgumentNullException(nameof(inputPdfPaths));
            if (string.IsNullOrWhiteSpace(outputPdfPath)) throw new ArgumentException("Output path required.", nameof(outputPdfPath));

            using var output = new PdfDocument();
            foreach (var path in inputPdfPaths)
            {
                if (!File.Exists(path))
                    continue;

                using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                for (var i = 0; i < input.PageCount; i++)
                    output.AddPage(input.Pages[i]);
            }

            output.Save(outputPdfPath);
        }

        public static void AppendImageAsPage(PdfDocument target, Stream imageStream)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (imageStream == null) throw new ArgumentNullException(nameof(imageStream));

            var page = target.AddPage();
            page.Size = PageSize.A4;

            using var xImg = XImage.FromStream(imageStream);
            if (xImg.PixelWidth > xImg.PixelHeight)
                page.Orientation = PageOrientation.Landscape;

            using var gfx = XGraphics.FromPdfPage(page);
            var margin = 20.0;
            var maxW = page.Width.Point - 2 * margin;
            var maxH = page.Height.Point - 2 * margin;

            var scale = Math.Min(maxW / xImg.PointWidth, maxH / xImg.PointHeight);
            var drawW = xImg.PointWidth * scale;
            var drawH = xImg.PointHeight * scale;
            var x = (page.Width.Point - drawW) / 2.0;
            var y = (page.Height.Point - drawH) / 2.0;

            gfx.DrawImage(xImg, x, y, drawW, drawH);
        }

        public static void AppendPdfPages(PdfDocument target, Stream pdfStream)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (pdfStream == null) throw new ArgumentNullException(nameof(pdfStream));

            using var input = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);
            for (var i = 0; i < input.PageCount; i++)
                target.AddPage(input.Pages[i]);
        }
    }
}
