using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using Newtonsoft.Json;

namespace FaxTracker.Core.Services
{
    public sealed class BackupConfig
    {
        public string BackupRoot { get; set; } = string.Empty;
        public string DataDir { get; set; } = string.Empty;
        public string BaseDir { get; set; } = string.Empty;
        public string MariaBackupPath { get; set; } = string.Empty;
        public string ServiceName { get; set; } = "MariaDB";
        public string ExtraArgs { get; set; } = string.Empty;

        public static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "FaxTracker",
            "backup-config.json");

        public static BackupConfig Load(string? path = null)
        {
            var file = string.IsNullOrWhiteSpace(path) ? FilePath : path!;
            try
            {
                if (File.Exists(file))
                {
                    var loaded = JsonConvert.DeserializeObject<BackupConfig>(File.ReadAllText(file, Encoding.UTF8));
                    if (loaded != null)
                    {
                        if (string.IsNullOrWhiteSpace(loaded.ServiceName))
                            loaded.ServiceName = "MariaDB";
                        return loaded;
                    }
                }
            }
            catch
            {
                // Corrupt config falls back to defaults.
            }

            return new BackupConfig();
        }

        public void Save(string? path = null)
        {
            var file = string.IsNullOrWhiteSpace(path) ? FilePath : path!;
            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(file, JsonConvert.SerializeObject(this, Formatting.Indented), Encoding.UTF8);
        }

        /// <summary>Resolves mariabackup.exe from configuration, MariaDB base dir, or common install paths.</summary>
        public string ResolveMariaBackupPath()
        {
            if (!string.IsNullOrWhiteSpace(MariaBackupPath) && File.Exists(MariaBackupPath))
                return MariaBackupPath;

            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(BaseDir))
                candidates.Add(Path.Combine(BaseDir, "bin", "mariabackup.exe"));

            foreach (var programFiles in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                     })
            {
                if (string.IsNullOrWhiteSpace(programFiles) || !Directory.Exists(programFiles))
                    continue;

                try
                {
                    foreach (var dir in Directory.GetDirectories(programFiles, "MariaDB*"))
                        candidates.Add(Path.Combine(dir, "bin", "mariabackup.exe"));
                }
                catch
                {
                    // Ignore unreadable Program Files.
                }
            }

            var configured = candidates.FirstOrDefault(File.Exists);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                MariaBackupPath = configured;
                return configured;
            }

            return string.IsNullOrWhiteSpace(MariaBackupPath) ? string.Empty : MariaBackupPath;
        }
    }

    public sealed class BackupManifest
    {
        public const string FileName = "backup-manifest.json";

        public List<BackupInfo> Backups { get; set; } = new List<BackupInfo>();
        public DateTime? LastAttemptAt { get; set; }
        public bool? LastAttemptSucceeded { get; set; }
        public string? LastAttemptKind { get; set; }
        public string? LastAttemptFolder { get; set; }
        public string? LastError { get; set; }
        public DateTime? LastSuccessAt { get; set; }
        public string? LastSuccessFolder { get; set; }
        public DateTime? LastRestoreAt { get; set; }
        public string? LastRestoreTargetDate { get; set; }
        public bool? LastRestoreSucceeded { get; set; }
        public string? LastRestoreError { get; set; }

        public static BackupManifest Load(string backupRoot)
        {
            if (string.IsNullOrWhiteSpace(backupRoot))
                return new BackupManifest();

            try
            {
                var file = Path.Combine(backupRoot, FileName);
                if (File.Exists(file))
                {
                    var loaded = JsonConvert.DeserializeObject<BackupManifest>(File.ReadAllText(file, Encoding.UTF8));
                    if (loaded != null)
                    {
                        loaded.Backups ??= new List<BackupInfo>();
                        return loaded;
                    }
                }
            }
            catch
            {
                // Corrupt manifest: behave as if no backups exist yet.
            }

            return new BackupManifest();
        }

        public void Save(string backupRoot)
        {
            if (string.IsNullOrWhiteSpace(backupRoot))
                throw new ArgumentException("مجلد النسخ الاحتياطي مطلوب.", nameof(backupRoot));

            Directory.CreateDirectory(backupRoot);
            var file = Path.Combine(backupRoot, FileName);
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(this, Formatting.Indented), Encoding.UTF8);
            if (File.Exists(file))
                File.Delete(file);
            File.Move(temp, file);
        }
    }

    public sealed class BackupResult
    {
        public bool Succeeded { get; set; }
        public string Message { get; set; } = string.Empty;
        public string? Folder { get; set; }
        public BackupKind? Kind { get; set; }
        public string? LogPath { get; set; }

        public static BackupResult Fail(string message, string? logPath = null, BackupKind? kind = null) =>
            new BackupResult { Succeeded = false, Message = message, LogPath = logPath, Kind = kind };

        public static BackupResult Ok(string message, string? folder = null, BackupKind? kind = null, string? logPath = null) =>
            new BackupResult { Succeeded = true, Message = message, Folder = folder, Kind = kind, LogPath = logPath };
    }

    public static class BackupRunner
    {
        private const string CheckpointFile = "xtrabackup_checkpoints";

        public static async Task<(string? DataDir, string? BaseDir)> DiscoverServerPathsAsync(
            Db db,
            CancellationToken cancellationToken = default)
        {
            if (db == null)
                throw new ArgumentNullException(nameof(db));

            using var conn = await db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var row = await conn.QuerySingleOrDefaultAsync<ServerPathsRow>(
                new CommandDefinition("SELECT @@datadir AS DataDir, @@basedir AS BaseDir;", cancellationToken: cancellationToken))
                .ConfigureAwait(false);

            if (row == null)
                return (null, null);

            return (TrimDir(row.DataDir), TrimDir(row.BaseDir));
        }

        public static bool IsAdministrator()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static async Task<BackupResult> RunBackupAsync(
            BackupConfig config,
            DateTime? nowOverride = null,
            Action<string>? onOutput = null,
            CancellationToken cancellationToken = default)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            var now = nowOverride ?? DateTime.Now;
            var root = config.BackupRoot?.Trim() ?? string.Empty;
            if (root.Length == 0)
                return BackupResult.Fail("لم يتم تحديد مجلد النسخ الاحتياطي بعد.");

            if (!Directory.Exists(root))
            {
                try
                {
                    Directory.CreateDirectory(root);
                }
                catch (Exception ex)
                {
                    return BackupResult.Fail($"مجلد النسخ الاحتياطي غير متاح: {root} ({ex.Message})");
                }
            }

            var manifest = BackupManifest.Load(root);
            var plan = BackupPlanner.Next(manifest.Backups, now);
            BackupResult RecordFailure(string message, string? logPath = null)
            {
                manifest.LastAttemptAt = now;
                manifest.LastAttemptSucceeded = false;
                manifest.LastAttemptKind = plan.Kind.ToString();
                manifest.LastAttemptFolder = null;
                manifest.LastError = message;
                TrySaveManifest(manifest, root);
                return BackupResult.Fail(message, logPath, plan.Kind);
            }

            if (string.IsNullOrWhiteSpace(config.DataDir) || !Directory.Exists(config.DataDir))
                return RecordFailure("مجلد بيانات MariaDB (datadir) غير موجود أو غير محدد.");

            if (plan.Kind == BackupKind.Incremental)
            {
                var basePath = string.IsNullOrWhiteSpace(plan.BaseFolder) ? null : Path.Combine(root, plan.BaseFolder!);
                if (basePath == null || !Directory.Exists(basePath))
                    return RecordFailure("تعذر العثور على النسخة الأساسية للنسخ التزايدي. سيُعاد إنشاء نسخة كاملة في المحاولة القادمة.");
            }

            var exe = config.ResolveMariaBackupPath();
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                return RecordFailure("لم يتم العثور على أداة mariabackup.exe. تحقق من تثبيت MariaDB.");

            var folderName = BuildFolderName(plan.Kind, now, root);
            var targetDir = Path.Combine(root, folderName);
            var logPath = PrepareLogPath(root, folderName);

            var args = new StringBuilder();
            args.Append("--backup");
            args.Append($" --datadir=\"{config.DataDir}\"");
            args.Append($" --target-dir=\"{targetDir}\"");
            if (plan.Kind == BackupKind.Incremental)
            {
                args.Append(" --incremental");
                args.Append($" --incremental-basedir=\"{Path.Combine(root, plan.BaseFolder!)}\"");
            }
            if (!string.IsNullOrWhiteSpace(config.ExtraArgs))
                args.Append(' ').Append(config.ExtraArgs.Trim());

            ProcessOutcome outcome;
            try
            {
                outcome = await RunProcessAsync(exe, args.ToString(), logPath, onOutput, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return RecordFailure($"تعذر تشغيل أداة النسخ الاحتياطي: {ex.Message}", logPath);
            }

            if (!outcome.Succeeded)
            {
                var error = string.IsNullOrWhiteSpace(outcome.Error)
                    ? $"فشل النسخ الاحتياطي (رمز الخروج {outcome.ExitCode})."
                    : $"فشل النسخ الاحتياطي: {outcome.Error}";
                return RecordFailure(error, logPath);
            }

            if (!File.Exists(Path.Combine(targetDir, CheckpointFile)))
            {
                return RecordFailure(
                    "لم يكتمل النسخ الاحتياطي (ملف الفحص غير موجود). لم تُحذف أي نسخة قديمة.",
                    logPath);
            }

            manifest.Backups.Add(new BackupInfo(folderName, plan.Kind, now));
            manifest.LastAttemptAt = now;
            manifest.LastAttemptSucceeded = true;
            manifest.LastAttemptKind = plan.Kind.ToString();
            manifest.LastAttemptFolder = folderName;
            manifest.LastError = null;
            manifest.LastSuccessAt = now;
            manifest.LastSuccessFolder = folderName;
            TrySaveManifest(manifest, root);

            // Retention runs only after a successful full backup, and only removes whole chains.
            var deletions = BackupPlanner.DeletionsAfter(plan, fullSucceeded: true);
            if (deletions.Count > 0)
            {
                var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var relative in deletions)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var path = Path.Combine(root, relative);
                    try
                    {
                        if (Directory.Exists(path))
                            Directory.Delete(path, recursive: true);
                        removed.Add(relative);
                    }
                    catch
                    {
                        // Leave the entry in the manifest so the next successful full retries it.
                    }
                }

                if (removed.Count > 0)
                {
                    manifest.Backups.RemoveAll(b => removed.Contains(b.Folder));
                    TrySaveManifest(manifest, root);
                }
            }

            var message = plan.Kind == BackupKind.Full
                ? $"تم إنشاء نسخة احتياطية كاملة: {folderName}"
                : $"تم إنشاء نسخة احتياطية تزايدية: {folderName}";
            return BackupResult.Ok(message, folderName, plan.Kind, logPath);
        }

        public static async Task<BackupResult> RestoreAsync(
            BackupConfig config,
            DateTime targetDate,
            Action<string>? onOutput = null,
            CancellationToken cancellationToken = default)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            var root = config.BackupRoot?.Trim() ?? string.Empty;
            if (root.Length == 0 || !Directory.Exists(root))
                return BackupResult.Fail("مجلد النسخ الاحتياطي غير متاح.");

            var manifest = BackupManifest.Load(root);
            void RecordRestore(bool success, string? error)
            {
                manifest.LastRestoreAt = DateTime.Now;
                manifest.LastRestoreTargetDate = targetDate.ToString("yyyy-MM-dd");
                manifest.LastRestoreSucceeded = success;
                manifest.LastRestoreError = error;
                TrySaveManifest(manifest, root);
            }

            if (!IsAdministrator())
            {
                const string adminError = "تتطلب الاستعادة صلاحيات المسؤول (تشغيل كمسؤول).";
                RecordRestore(false, adminError);
                return BackupResult.Fail(adminError);
            }

            if (string.IsNullOrWhiteSpace(config.DataDir) || !Directory.Exists(config.DataDir))
            {
                const string dataError = "مجلد بيانات MariaDB (datadir) غير موجود أو غير محدد.";
                RecordRestore(false, dataError);
                return BackupResult.Fail(dataError);
            }

            var exe = config.ResolveMariaBackupPath();
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                const string toolError = "لم يتم العثور على أداة mariabackup.exe. تحقق من تثبيت MariaDB.";
                RecordRestore(false, toolError);
                return BackupResult.Fail(toolError);
            }

            var chains = BackupPlanner.BuildChains(manifest.Backups);
            var targetDay = targetDate.Date;
            var chain = chains.LastOrDefault(c => c[0].TakenAt.Date <= targetDay);
            if (chain == null || chain.Count == 0)
            {
                const string chainError = "لا توجد نسخة احتياطية كاملة بهذا التاريخ أو قبله.";
                RecordRestore(false, chainError);
                return BackupResult.Fail(chainError);
            }

            var increments = chain.Skip(1).Where(b => b.TakenAt.Date <= targetDay).ToList();
            var includedFolders = new[] { chain[0] }.Concat(increments).ToList();
            foreach (var backup in includedFolders)
            {
                if (!Directory.Exists(Path.Combine(root, backup.Folder)))
                {
                    var missing = $"مجلد النسخة الاحتياطية غير موجود: {backup.Folder}";
                    RecordRestore(false, missing);
                    return BackupResult.Fail(missing);
                }
            }

            var logPath = PrepareLogPath(root, $"restore_{DateTime.Now:yyyyMMdd_HHmmss}");
            var stamp = Guid.NewGuid().ToString("N");
            var stageRoot = Path.Combine(Path.GetTempPath(), "FaxTrackerRestore_" + stamp);
            var stageData = Path.Combine(stageRoot, "data");
            var log = new List<string>();
            void Log(string line)
            {
                log.Add(line);
                onOutput?.Invoke(line);
            }

            try
            {
                Directory.CreateDirectory(stageRoot);

                Log($"[{DateTime.Now:HH:mm:ss}] نسخ النسخة الكاملة: {chain[0].Folder}");
                CopyDirectory(Path.Combine(root, chain[0].Folder), stageData);

                var incCopies = new List<string>();
                for (var i = 0; i < increments.Count; i++)
                {
                    var dest = Path.Combine(stageRoot, $"inc_{i}");
                    CopyDirectory(Path.Combine(root, increments[i].Folder), dest);
                    incCopies.Add(dest);
                }

                var prepare = await RunProcessAsync(
                    exe,
                    $"--prepare --target-dir=\"{stageData}\"",
                    logPath + ".prepare",
                    onOutput,
                    cancellationToken).ConfigureAwait(false);
                if (!prepare.Succeeded)
                {
                    RecordRestore(false, "فشل تحضير النسخة الكاملة: " + prepare.Error);
                    return BackupResult.Fail("فشل تحضير النسخة الكاملة: " + prepare.Error, logPath);
                }

                for (var i = 0; i < incCopies.Count; i++)
                {
                    Log($"[{DateTime.Now:HH:mm:ss}] تطبيق النسخة التزايدية: {increments[i].Folder}");
                    var prepInc = await RunProcessAsync(
                        exe,
                        $"--prepare --target-dir=\"{stageData}\" --incremental-dir=\"{incCopies[i]}\"",
                        logPath + $".prepare{i}",
                        onOutput,
                        cancellationToken).ConfigureAwait(false);
                    if (!prepInc.Succeeded)
                    {
                        RecordRestore(false, "فشل تحضير النسخة التزايدية: " + prepInc.Error);
                        return BackupResult.Fail("فشل تحضير النسخة التزايدية: " + prepInc.Error, logPath);
                    }
                }

                Log($"[{DateTime.Now:HH:mm:ss}] إيقاف خدمة MariaDB: {config.ServiceName}");
                var serviceStopped = false;
                try
                {
                    using var controller = new ServiceController(config.ServiceName);
                    if (controller.Status != ServiceControllerStatus.Stopped)
                    {
                        controller.Stop();
                        controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(90));
                    }
                    serviceStopped = true;

                    Log($"[{DateTime.Now:HH:mm:ss}] استبدال ملفات البيانات في: {config.DataDir}");
                    ClearDirectory(config.DataDir);
                    CopyDirectory(stageData, config.DataDir);

                    controller.Refresh();
                    if (controller.Status != ServiceControllerStatus.Running)
                    {
                        controller.Start();
                        controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(120));
                    }
                }
                catch (Exception ex)
                {
                    // Make sure the database service is brought back up after a failure.
                    try
                    {
                        using var controller = new ServiceController(config.ServiceName);
                        controller.Refresh();
                        if (serviceStopped && controller.Status == ServiceControllerStatus.Stopped)
                        {
                            controller.Start();
                            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(120));
                        }
                    }
                    catch
                    {
                        // Report the original failure.
                    }

                    var message = $"فشلت الاستعادة: {ex.Message}";
                    Log(message);
                    RecordRestore(false, message);
                    return BackupResult.Fail(message, logPath);
                }

                var okMessage = $"تمت استعادة النسخة الاحتياطية بتاريخ {chain[0].TakenAt:yyyy-MM-dd} ({1 + incCopies.Count} مجلد).";
                Log(okMessage);
                RecordRestore(true, null);
                return BackupResult.Ok(okMessage, chain[0].Folder, BackupKind.Full, logPath);
            }
            catch (Exception ex)
            {
                var message = $"فشلت الاستعادة: {ex.Message}";
                RecordRestore(false, message);
                return BackupResult.Fail(message, logPath);
            }
            finally
            {
                try
                {
                    WriteLog(logPath, log);
                }
                catch
                {
                    // Best effort logging.
                }

                TryDeleteDirectory(stageRoot);
            }
        }

        private static string BuildFolderName(BackupKind kind, DateTime now, string root)
        {
            var prefix = kind == BackupKind.Full ? "full" : "inc";
            var baseName = $"{prefix}_{now:yyyyMMdd_HHmmss}";
            var name = baseName;
            var suffix = 2;
            while (Directory.Exists(Path.Combine(root, name)))
                name = baseName + "_" + suffix++;
            return name;
        }

        private static string PrepareLogPath(string root, string nameWithoutExt)
        {
            try
            {
                var logs = Path.Combine(root, "logs");
                Directory.CreateDirectory(logs);
                return Path.Combine(logs, nameWithoutExt + ".log");
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "FaxTracker_" + nameWithoutExt + ".log");
            }
        }

        private static void WriteLog(string path, IEnumerable<string> lines)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.AppendAllLines(path, lines, Encoding.UTF8);
        }

        private static void TrySaveManifest(BackupManifest manifest, string root)
        {
            try
            {
                manifest.Save(root);
            }
            catch
            {
                // Manifest persistence errors are reported by the next read.
            }
        }

        private static async Task<ProcessOutcome> RunProcessAsync(
            string fileName,
            string arguments,
            string logPath,
            Action<string>? onOutput,
            CancellationToken cancellationToken)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = new Process { StartInfo = psi };
            if (!process.Start())
                return new ProcessOutcome { ExitCode = -1, Error = "تعذر بدء العملية." };

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            using (cancellationToken.Register(() =>
                   {
                       try
                       {
                           if (!process.HasExited)
                               process.Kill();
                       }
                       catch
                       {
                           // Ignore kill races.
                       }
                   }))
            {
                await Task.Run(() => process.WaitForExit(), CancellationToken.None).ConfigureAwait(false);
            }

            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            var exitCode = process.ExitCode;

            var log = new StringBuilder();
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {Path.GetFileName(fileName)} {arguments}");
            if (!string.IsNullOrWhiteSpace(stdout)) log.AppendLine(stdout.TrimEnd());
            if (!string.IsNullOrWhiteSpace(stderr)) log.AppendLine("STDERR: " + stderr.TrimEnd());
            log.AppendLine($"ExitCode: {exitCode}");
            try
            {
                WriteLog(logPath, new[] { log.ToString() });
            }
            catch
            {
                // Logging must never mask the backup result.
            }
            onOutput?.Invoke(stdout);

            var error = exitCode == 0
                ? string.Empty
                : (LastMeaningfulLine(stderr) ?? LastMeaningfulLine(stdout) ?? string.Empty);
            return new ProcessOutcome { ExitCode = exitCode, Error = error };
        }

        private static string? LastMeaningfulLine(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            var lines = text!.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToList();
            return lines.Count > 0 ? lines[lines.Count - 1] : null;
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source))
            {
                var target = Path.Combine(destination, Path.GetFileName(file));
                File.Copy(file, target, overwrite: true);
            }
            foreach (var dir in Directory.GetDirectories(source))
            {
                var target = Path.Combine(destination, Path.GetFileName(dir));
                CopyDirectory(dir, target);
            }
        }

        private static void ClearDirectory(string directory)
        {
            foreach (var file in Directory.GetFiles(directory))
                File.Delete(file);
            foreach (var dir in Directory.GetDirectories(directory))
                Directory.Delete(dir, recursive: true);
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch
            {
                // Best effort temp cleanup.
            }
        }

        private static string TrimDir(string? path) =>
            string.IsNullOrWhiteSpace(path) ? string.Empty : path!.Trim().TrimEnd('\\', '/');

        private sealed class ServerPathsRow
        {
            public string? DataDir { get; set; }
            public string? BaseDir { get; set; }
        }

        private sealed class ProcessOutcome
        {
            public int ExitCode { get; set; }
            public string Error { get; set; } = string.Empty;
            public bool Succeeded => ExitCode == 0;
        }
    }
}
