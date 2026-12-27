using System;
using System.Threading;
using System.Windows.Forms;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.ServerApp.Forms;

namespace FaxTracker.ServerApp
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            using var mutex = new Mutex(true, "FaxTracker.ServerApp.SingleInstance", out var isNew);
            if (!isNew)
            {
                UiDialog.ShowInfo(null, "التطبيق يعمل بالفعل", "نسخة المكتب الرئيسي مفتوحة بالفعل.");
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) =>
            {
                AsyncRunner.LogException(e.Exception);
                UiDialog.ShowError(null, "خطأ غير متوقع", AsyncRunner.ToArabicErrorMessage(e.Exception));
            };
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                    AsyncRunner.LogException(ex);
            };

            if (args.Length > 0 && string.Equals(args[0], "--ui-gallery", StringComparison.OrdinalIgnoreCase))
            {
                Application.Run(new UiGalleryForm());
                return;
            }

            using var login = new LoginForm();
            if (login.ShowDialog() != DialogResult.OK || login.AuthenticatedServices == null)
                return;

            Application.Run(new MainForm(login.AuthenticatedServices));
        }
    }
}
