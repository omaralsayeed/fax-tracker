using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using FaxTracker.ClientApp.Forms;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;

namespace FaxTracker.ClientApp
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            var startInTray = args != null && args.Any(a =>
                string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

            using var mutex = new Mutex(true, "FaxTracker.ClientApp.SingleInstance", out var isNew);
            if (!isNew)
            {
                if (!startInTray)
                    UiDialog.ShowInfo(null, "التطبيق يعمل بالفعل", "نسخة الفرع مفتوحة بالفعل على هذا الجهاز.");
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

            var allowAutoLogin = startInTray;
            while (true)
            {
                using var login = new LoginForm { AutoLogin = allowAutoLogin };
                if (login.ShowDialog() != DialogResult.OK || login.Services == null)
                    return;

                var startHidden = allowAutoLogin && login.LoggedInAutomatically;
                using var main = new MainForm(login.Services, startHidden);
                Application.Run(main);

                login.Services.Api.Dispose();
                if (!main.LogoutRequested)
                    return;

                // Subsequent login after manual logout must show the login window.
                allowAutoLogin = false;
            }
        }
    }
}
