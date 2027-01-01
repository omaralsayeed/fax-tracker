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
        private IRandomAccessStream? _pdfStream;
        private uint _currentPageIndex;

        private AttachmentViewer(AttachmentInfo info)
        {
            Text = $"معاينة المرفق — {info.FileName}";
            ApplyDialogBounds(null, 920, 740);

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 56,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = FaxTheme.Surface,
                Padding = new Padding(FaxTheme.Space2)
            };

            _prevPageBtn = new UiButton
            {
                Text = "الصفحة السابقة",
                Variant = UiButtonVariant.Outline,
                Width = 180,
                Margin = new Padding(FaxTheme.Space3, 0, FaxTheme.Space3, 0),
                Enabled = false
            };
            _nextPageBtn = new UiButton
            {
                Text = "الصفحة التالية",
                Variant = UiButtonVariant.Outline,
                Width = 180,
                Margin = new Padding(FaxTheme.Space2, 0, FaxTheme.Space2, 0),
                Enabled = false
            };
            _pageLabel = new Label
            {
                AutoSize = true,
                Font = FaxTheme.BodyBold,
                ForeColor = FaxTheme.Foreground,
                Padding = new Padding(FaxTheme.Space3, 8, FaxTheme.Space3, 0),
                Text = "صفحة 1 من 1"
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

            var closeBtn = new UiButton
            {
                Text = "إغلاق",
                Variant = UiButtonVariant.Outline,
                Width = 96,
                Margin = new Padding(FaxTheme.Space2, 0, 0, 0)
            };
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

        public static void ShowPrepared(IWin32Window? owner, PreparedFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));

            var info = new AttachmentInfo(0, 0, file.Name, file.Type, file.Data.LongLength);
            using var viewer = new AttachmentViewer(info);
            viewer.Shown += async (_, _) => await viewer.LoadPreparedAsync(file);
            viewer.ShowDialog(owner);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pictureBox.Image?.Dispose();
                _pdfDoc = null;
                _pdfStream?.Dispose();
                _pdfStream = null;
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
                await LoadFromStreamAsync(attachment.Type);
            });
        }

        private async Task LoadPreparedAsync(PreparedFile file)
        {
            await AsyncRunner.RunAsync(this, async ct =>
            {
                _dataStream.SetLength(0);
                await _dataStream.WriteAsync(file.Data, 0, file.Data.Length, ct);
                _dataStream.Position = 0;
                await LoadFromStreamAsync(file.Type);
                await Task.CompletedTask;
            });
        }

        private async Task LoadFromStreamAsync(string? type)
        {
            if (string.Equals(type, "application/pdf", StringComparison.OrdinalIgnoreCase))
            {
                _pdfDoc = null;
                _pdfStream?.Dispose();
                _pdfStream = _dataStream.AsRandomAccessStream();
                _pdfDoc = await PdfDocument.LoadFromStreamAsync(_pdfStream);
                _currentPageIndex = 0;
                await RenderPdfPageAsync();
            }
            else
            {
                _pictureBox.Image?.Dispose();
                _pictureBox.Image = Image.FromStream(_dataStream);
                _pageLabel.Text = "صفحة 1 من 1";
                _prevPageBtn.Enabled = false;
                _nextPageBtn.Enabled = false;
            }

            _spinner.Active = false;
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
