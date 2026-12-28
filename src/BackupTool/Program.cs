using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using FaxTracker.Core.Services;

namespace FaxTracker.BackupTool
{
    internal static class Program
    {
        private static async Task<int> Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
                // Console encoding may be unavailable when output is redirected.
            }

            if (args == null || args.Length == 0)
            {
                PrintUsage();
                return 2;
            }

            var command = args[0].Trim().ToLowerInvariant();
            string? configPath = null;
            var positional = new System.Collections.Generic.List<string>();
            for (var i = 1; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--config", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    configPath = args[++i];
                }
                else
                {
                    positional.Add(args[i]);
                }
            }

            switch (command)
            {
                case "backup":
                    return await RunBackupAsync(configPath).ConfigureAwait(false);

                case "restore":
                    if (positional.Count == 0)
                    {
                        Console.Error.WriteLine("تاريخ الاستعادة مطلوب بصيغة yyyy-MM-dd.");
                        return 2;
                    }
                    if (!DateTime.TryParseExact(
                            positional[0],
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out var targetDate))
                    {
                        Console.Error.WriteLine("صيغة التاريخ غير صحيحة. استخدم yyyy-MM-dd.");
                        return 2;
                    }
                    return await RestoreWithElevationAsync(targetDate, configPath).ConfigureAwait(false);

                case "schedule":
                    return ScheduleTask();

                case "status":
                    PrintStatus(configPath);
                    return 0;

                default:
                    PrintUsage();
                    return 2;
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("الاستخدام:");
            Console.WriteLine("  FaxTracker.BackupTool backup [--config <path>]");
            Console.WriteLine("  FaxTracker.BackupTool restore <yyyy-MM-dd> [--config <path>]");
            Console.WriteLine("  FaxTracker.BackupTool schedule");
            Console.WriteLine("  FaxTracker.BackupTool status [--config <path>]");
        }

        private static async Task<int> RunBackupAsync(string? configPath)
        {
            var config = BackupConfig.Load(configPath);
            var result = await BackupRunner.RunBackupAsync(
                config,
                nowOverride: null,
                onOutput: line =>
                {
                    if (!string.IsNullOrWhiteSpace(line))
                        Console.WriteLine(line);
                }).ConfigureAwait(false);

            if (result.Succeeded)
            {
                Console.WriteLine(result.Message);
                return 0;
            }

            Console.Error.WriteLine(result.Message);
            if (!string.IsNullOrWhiteSpace(result.LogPath))
                Console.Error.WriteLine("سجل العملية: " + result.LogPath);
            return 1;
        }

        private static async Task<int> RestoreWithElevationAsync(DateTime targetDate, string? configPath)
        {
            if (!BackupRunner.IsAdministrator())
            {
                var exe = Assembly.GetExecutingAssembly().Location;
                var arguments = $"restore {targetDate:yyyy-MM-dd}" +
                                (string.IsNullOrWhiteSpace(configPath) ? string.Empty : $" --config \"{configPath}\"");
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = arguments,
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using var child = Process.Start(psi);
                    if (child == null)
                    {
                        Console.Error.WriteLine("تعذر بدء عملية الاستعادة بصلاحيات المسؤول.");
                        return 1;
                    }
                    child.WaitForExit();
                    return child.ExitCode;
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
                {
                    Console.Error.WriteLine("تم إلغاء طلب صلاحيات المسؤول. لم تتم الاستعادة.");
                    return 1;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("تعذر رفع الصلاحيات: " + ex.Message);
                    return 1;
                }
            }

            var config = BackupConfig.Load(configPath);
            var result = await BackupRunner.RestoreAsync(
                config,
                targetDate,
                onOutput: line =>
                {
                    if (!string.IsNullOrWhiteSpace(line))
                        Console.WriteLine(line);
                }).ConfigureAwait(false);

            if (result.Succeeded)
            {
                Console.WriteLine(result.Message);
                return 0;
            }

            Console.Error.WriteLine(result.Message);
            if (!string.IsNullOrWhiteSpace(result.LogPath))
                Console.Error.WriteLine("سجل العملية: " + result.LogPath);
            return 1;
        }

        private static int ScheduleTask()
        {
            if (!BackupRunner.IsAdministrator())
            {
                try
                {
                    var exe = Assembly.GetExecutingAssembly().Location;
                    var psi = new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = "schedule",
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using var child = Process.Start(psi);
                    child?.WaitForExit();
                    return child?.ExitCode ?? 1;
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
                {
                    Console.Error.WriteLine("تم إلغاء طلب صلاحيات المسؤول.");
                    return 1;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("تعذر رفع الصلاحيات: " + ex.Message);
                    return 1;
                }
            }

            var exePath = Assembly.GetExecutingAssembly().Location;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = $"/Create /F /RL HIGHEST /SC DAILY /ST 02:00 /TN FaxTrackerBackup /TR \"\\\"{exePath}\\\" backup\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var process = Process.Start(psi);
                if (process == null)
                {
                    Console.Error.WriteLine("تعذر تشغيل schtasks.");
                    return 1;
                }
                var stdout = process.StandardOutput.ReadToEnd();
                var stderr = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    Console.Error.WriteLine("فشل إنشاء مهمة النسخ الاحتياطي المجدولة: " + (string.IsNullOrWhiteSpace(stderr) ? stdout : stderr));
                    return 1;
                }
                Console.WriteLine("تم إنشاء المهمة المجدولة FaxTrackerBackup (يومياً 02:00).");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("فشل إنشاء المهمة المجدولة: " + ex.Message);
                return 1;
            }
        }

        private static void PrintStatus(string? configPath)
        {
            var config = BackupConfig.Load(configPath);
            var manifest = BackupManifest.Load(config.BackupRoot);
            Console.WriteLine("مجلد النسخ الاحتياطي: " + config.BackupRoot);
            Console.WriteLine("آخر نجاح: " + (manifest.LastSuccessAt?.ToString("yyyy-MM-dd HH:mm") ?? "لا يوجد"));
            Console.WriteLine("آخر محاولة: " + (manifest.LastAttemptAt?.ToString("yyyy-MM-dd HH:mm") ?? "لا يوجد") +
                              (manifest.LastAttemptSucceeded.HasValue
                                  ? (manifest.LastAttemptSucceeded.Value ? " (ناجحة)" : " (فاشلة)")
                                  : string.Empty));
            if (!string.IsNullOrWhiteSpace(manifest.LastError))
                Console.WriteLine("آخر خطأ: " + manifest.LastError);
            Console.WriteLine("عدد المجلدات المسجلة: " + manifest.Backups.Count);
        }
    }
}
