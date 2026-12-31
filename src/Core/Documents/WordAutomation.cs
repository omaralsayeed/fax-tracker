using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace FaxTracker.Core.Documents
{
    public interface IWordAutomation : IDisposable
    {
        Task ToPdfAsync(string docxPath, string pdfPath, CancellationToken cancellationToken = default);
        Task PrintAsync(string docxPath, string? printerName, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Runs Microsoft Word COM late-binding on a single dedicated STA thread,
    /// reusing one WINWORD.EXE instance per job and always quitting cleanly on Dispose.
    /// </summary>
    public sealed class WordAutomation : IWordAutomation
    {
        private readonly BlockingCollection<Action> _queue = new BlockingCollection<Action>();
        private readonly Thread _staThread;
        private dynamic? _wordApp;
        private bool _disposed;

        public WordAutomation()
        {
            _staThread = new Thread(RunLoop)
            {
                IsBackground = true,
                Name = "WordAutomationSTA"
            };
            _staThread.SetApartmentState(ApartmentState.STA);
            _staThread.Start();
        }

        public Task ToPdfAsync(string docxPath, string pdfPath, CancellationToken cancellationToken = default)
        {
            return InvokeOnStaAsync(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureWord();
                dynamic? doc = null;
                try
                {
                    doc = _wordApp!.Documents.Open(docxPath, ReadOnly: true, Visible: false);
                    // 17 = wdExportFormatPDF
                    doc.ExportAsFixedFormat(pdfPath, 17);
                }
                finally
                {
                    CloseDoc(doc);
                }
            }, cancellationToken);
        }

        public Task PrintAsync(string docxPath, string? printerName, CancellationToken cancellationToken = default)
        {
            return InvokeOnStaAsync(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureWord();
                if (!string.IsNullOrWhiteSpace(printerName))
                    _wordApp!.ActivePrinter = printerName;

                dynamic? doc = null;
                try
                {
                    doc = _wordApp!.Documents.Open(docxPath, ReadOnly: true, Visible: false);
                    doc.PrintOut(Background: false);
                }
                finally
                {
                    CloseDoc(doc);
                }
            }, cancellationToken);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            _queue.CompleteAdding();
            _staThread.Join(TimeSpan.FromSeconds(10));
            _queue.Dispose();
        }

        private Task InvokeOnStaAsync(Action action, CancellationToken cancellationToken)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(WordAutomation));

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _queue.Add(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    tcs.TrySetCanceled(cancellationToken);
                    return;
                }

                try
                {
                    action();
                    tcs.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });

            return tcs.Task;
        }

        private void RunLoop()
        {
            try
            {
                foreach (var work in _queue.GetConsumingEnumerable())
                    work();
            }
            finally
            {
                QuitWord();
            }
        }

        private void EnsureWord()
        {
            if (_wordApp != null)
                return;

            var type = Type.GetTypeFromProgID("Word.Application")
                ?? throw new InvalidOperationException("برنامج Microsoft Word غير مثبت على هذا الجهاز.");

            _wordApp = Activator.CreateInstance(type)!;
            _wordApp.Visible = false;
            _wordApp.DisplayAlerts = 0; // wdAlertsNone
        }

        private static void CloseDoc(dynamic? doc)
        {
            if (ReferenceEquals(doc, null))
                return;

            object? comDoc = doc;
            try
            {
                ((dynamic)comDoc!).Close(SaveChanges: false);
            }
            catch
            {
                // Best effort when Word has already exited or disconnected.
            }
            finally
            {
                try
                {
                    if (comDoc != null && Marshal.IsComObject(comDoc))
                        Marshal.FinalReleaseComObject(comDoc);
                }
                catch
                {
                    // Never crash background STA thread during COM cleanup.
                }
            }
        }

        private void QuitWord()
        {
            if (ReferenceEquals(_wordApp, null))
                return;

            object? comApp = _wordApp;
            _wordApp = null;
            try
            {
                ((dynamic)comApp!).Quit(SaveChanges: false);
            }
            catch
            {
                // Best effort when Word has already exited or disconnected.
            }
            finally
            {
                try
                {
                    if (comApp != null && Marshal.IsComObject(comApp))
                        Marshal.FinalReleaseComObject(comApp);
                }
                catch
                {
                    // Never crash background STA thread during COM cleanup.
                }
            }
        }
    }
}
