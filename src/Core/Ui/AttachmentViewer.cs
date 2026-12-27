using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace FaxTracker.Core.Ui
{
    public sealed class AttachmentViewer : FaxForm
    {
        private readonly PictureBox _pictureBox;
        private readonly UiButton _prevPageBtn;
        private readonly UiButton _nextPageBtn;
        private readonly Label _pageLabel;
        private readonly UiSpinner _spinner;
        private readonly MemoryStream _dataStream = new MemoryStream();
        private PdfDocument? _pdfDoc;
        private uint _currentPageIndex;

        private AttachmentViewer(AttachmentInfo info)
        {
            Text = $"معاينة المرفق — {info.FileName}";
            ApplyDialogBounds(null, 920, 740);

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = FaxTheme.Surface,
                Padding = new Padding(FaxTheme.Space2)
            };

            _prevPageBtn = new UiButton { Text = "الصفحة السابقة", Variant = UiButtonVariant.Outline, Width = 120, Visible = false };
            _nextPageBtn = new UiButton { Text = "الصفحة التالية", Variant = UiButtonVariant.Outline, Width = 120, Visible = false };
            _pageLabel = new Label
            {
                AutoSize = true,
                Font = FaxTheme.BodyBold,
                ForeColor = FaxTheme.Foreground,
                Padding = new Padding(FaxTheme.Space3, 8, FaxTheme.Space3, 0),
                Visible = false
            };
            _spinner = new UiSpinner { Active = true, Margin = new Padding(8) };

            _prevPageBtn.Click += async (_, _) =>
            {
                if (_currentPageIndex > 0)
                {
                    _currentPageIndex--;
                    await RenderPdfPageAsync();
                }
            };
            _nextPageBtn.Click += async (_, _) =>
            {
                if (_pdfDoc != null && _currentPageIndex + 1 < _pdfDoc.PageCount)
                {
                    _currentPageIndex++;
                    await RenderPdfPageAsync();
                }
            };

            var closeBtn = new UiButton { Text = "إغلاق", Variant = UiButtonVariant.Outline, Width = 96 };
            closeBtn.Click += (_, _) => Close();

            toolbar.Controls.Add(closeBtn);
            toolbar.Controls.Add(_nextPageBtn);
            toolbar.Controls.Add(_pageLabel);
            toolbar.Controls.Add(_prevPageBtn);
            toolbar.Controls.Add(_spinner);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = FaxTheme.Background };
            _pictureBox = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = FaxTheme.Background
            };
            scroll.Controls.Add(_pictureBox);

            Controls.Add(scroll);
            Controls.Add(toolbar);
        }

        public static void Show(
            IWin32Window? owner,
            AttachmentInfo attachment,
            Func<int, Stream, CancellationToken, Task> loader)
        {
            if (attachment == null) throw new ArgumentNullException(nameof(attachment));
            if (loader == null) throw new ArgumentNullException(nameof(loader));

            using var viewer = new AttachmentViewer(attachment);
            viewer.Shown += async (_, _) => await viewer.LoadContentAsync(attachment, loader);
            viewer.ShowDialog(owner);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pictureBox.Image?.Dispose();
                _dataStream.Dispose();
            }
            base.Dispose(disposing);
        }

        private async Task LoadContentAsync(
            AttachmentInfo attachment,
            Func<int, Stream, CancellationToken, Task> loader)
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                await loader(attachment.Id, _dataStream, ct);
                _dataStream.Position = 0;

                if (string.Equals(attachment.Type, "application/pdf", StringComparison.OrdinalIgnoreCase))
                {
                    using var ras = _dataStream.AsRandomAccessStream();
                    _pdfDoc = await PdfDocument.LoadFromStreamAsync(ras);
                    _currentPageIndex = 0;
                    _prevPageBtn.Visible = true;
                    _nextPageBtn.Visible = true;
                    _pageLabel.Visible = true;
                    await RenderPdfPageAsync();
                }
                else
                {
                    _pictureBox.Image?.Dispose();
                    _pictureBox.Image = Image.FromStream(_dataStream);
                }

                _spinner.Active = false;
            });
        }

        private async Task RenderPdfPageAsync()
        {
            if (_pdfDoc == null)
                return;

            using var page = _pdfDoc.GetPage(_currentPageIndex);
            using var output = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(output);
            output.Seek(0);

            using var netStream = output.AsStreamForRead();
            _pictureBox.Image?.Dispose();
            _pictureBox.Image = Image.FromStream(netStream);

            _pageLabel.Text = $"صفحة {_currentPageIndex + 1} من {_pdfDoc.PageCount}";
            _prevPageBtn.Enabled = _currentPageIndex > 0;
            _nextPageBtn.Enabled = _currentPageIndex + 1 < _pdfDoc.PageCount;
        }
    }
}
