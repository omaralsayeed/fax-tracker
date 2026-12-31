using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Ui.Controls;

namespace FaxTracker.Core.Ui
{
    public static class AsyncRunner
    {
        private static readonly object LogLock = new object();

        public static string LogFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FaxTracker",
            "logs",
            "app.log");

        public static async Task RunAsync(
            Control owner,
            Func<CancellationToken, Task> work,
            CancellationToken cancellationToken = default)
        {
            if (owner == null)
                throw new ArgumentNullException(nameof(owner));
            if (work == null)
                throw new ArgumentNullException(nameof(work));

            var previousEnabled = owner.Enabled;
            var previousCursor = owner.Cursor;

            try
            {
                owner.Enabled = false;
                owner.Cursor = Cursors.WaitCursor;
                await work(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // User cancelled; no error dialog needed.
            }
            catch (Exception ex)
            {
                LogException(ex);
                var message = ToArabicErrorMessage(ex);
                UiDialog.ShowError(owner.FindForm(), "حدث خطأ", message);
            }
            finally
            {
                if (!owner.IsDisposed)
                {
                    owner.Enabled = previousEnabled;
                    owner.Cursor = previousCursor;
                }
            }
        }

        public static void LogException(Exception ex)
        {
            try
            {
                var path = LogFilePath;
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}{new string('-', 60)}{Environment.NewLine}";
                lock (LogLock)
                {
                    File.AppendAllText(path, entry, Encoding.UTF8);
                }
            }
            catch
            {
                // Never throw from logging.
            }
        }

        public static string ToArabicErrorMessage(Exception ex)
        {
            if (ex == null)
                return "حدث خطأ غير متوقع.";

            if (ex is FaxTracker.Core.Api.ApiException apiEx)
                return apiEx.Message;

            if (ex is System.Net.Http.HttpRequestException || ex is System.Net.Sockets.SocketException || ex is TimeoutException)
                return "تعذر الاتصال بخادم API. تأكد من تشغيل خدمة الخادم والشبكة.";

            if (ex is MySqlConnector.MySqlException myEx)
            {
                return myEx.Number switch
                {
                    1042 or 2002 or 2003 => "تعذر الاتصال بخادم قاعدة البيانات. تأكد من تشغيل الخادم والشبكة.",
                    1045 => "اسم المستخدم أو كلمة المرور غير صحيحة.",
                    1142 => "ليس لديك صلاحية لتنفيذ هذا الإجراء.",
                    1062 => "توجد بيانات مكررة بالفعل.",
                    _ => !string.IsNullOrWhiteSpace(myEx.Message) ? myEx.Message : "حدث خطأ في قاعدة البيانات."
                };
            }

            return !string.IsNullOrWhiteSpace(ex.Message) ? ex.Message : "حدث خطأ غير متوقع.";
        }
    }
}
