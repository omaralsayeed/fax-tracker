using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Models;
using FaxTracker.Core.Services;
using FaxTracker.Core.Ui;
using FaxTracker.Core.Ui.Controls;
using FaxTracker.Core.Ui.Theme;

namespace FaxTracker.ServerApp.Forms.Settings
{
    internal sealed class BackupForm : FaxForm
    {
        private readonly ServerServices _services;
        private readonly UiBanner _banner;
        private readonly UiInput _rootInput;
        private readonly UiStatCard _lastSuccessCard;
        private readonly UiStatCard _kindCard;
        private readonly UiStatCard _chainsCard;
        private readonly UiStatCard _nextPlanCard;
        private readonly UiButton _backupNowBtn;
        private readonly UiButton _saveRootBtn;
        private readonly UiButton _scheduleBtn;
        private readonly FlowLayoutPanel _chainsPanel;
        private readonly List<UiCard> _chainRows = new List<UiCard>();

        private BackupConfig _config = new BackupConfig();
        private bool _busy;

        public BackupForm(ServerServices services)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));

            Text = "النسخ الاحتياطي والاستعادة";
            ApplyDialogBounds(null, 960, 700);
            MinimumSize = new Size(FaxTheme.MinWindowWidth, FaxTheme.MinWindowHeight);

            var header = new UiSectionHeader
            {
                Title = "النسخ الاحتياطي والاستعادة",
                Subtitle = "نسخة كاملة أسبوعياً ونسخ تزايدية يومياً على القرص الخارجي، مع الاحتفاظ بأربعة أسابيع"
            };

            _banner = new UiBanner { Dock = DockStyle.Top };

            var stats = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 112,
                WrapContents = true,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 0, FaxTheme.Space2)
            };

            _lastSuccessCard = new UiStatCard { Title = "آخر نسخة ناجحة", Width = 205, Margin = new Padding(0, 0, 8, 8) };
            _kindCard = new UiStatCard { Title = "نوع آخر نسخة", Width = 205, Margin = new Padding(0, 0, 8, 8) };
            _chainsCard = new UiStatCard { Title = "السلاسل المحفوظة", Width = 205, Margin = new Padding(0, 0, 8, 8) };
            _nextPlanCard = new UiStatCard { Title = "الخطة القادمة", Width = 205, Margin = new Padding(0, 0, 8, 8), AccentColor = FaxTheme.Accent };
            stats.Controls.Add(_lastSuccessCard);
            stats.Controls.Add(_kindCard);
            stats.Controls.Add(_chainsCard);
            stats.Controls.Add(_nextPlanCard);

            var configCard = new UiCard
            {
                Dock = DockStyle.Top,
                Height = 150,
                Padding = new Padding(FaxTheme.Space4),
                Margin = new Padding(0, 0, 0, 10)
            };

            var rootLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 26,
                Font = FaxTheme.CaptionBold,
                ForeColor = FaxTheme.MutedForeground,
                Text = "مجلد النسخ الاحتياطي (يُفضَّل قرص خارجي):"
            };

            var rootRow = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = FaxTheme.Surface
            };

            var browseBtn = new UiButton
            {
                Text = "استعراض...",
                Variant = UiButtonVariant.Outline,
                Width = 110,
                Height = FaxTheme.CompactControlHeight,
                Dock = DockStyle.None
            };
            browseBtn.Click += (_, _) => BrowseRoot();

            _rootInput = new UiInput
            {
                AccessibleName = "مجلد النسخ الاحتياطي"
            };

            rootRow.Controls.Add(_rootInput);
            rootRow.Controls.Add(browseBtn);
            rootRow.Resize += (_, _) =>
            {
                browseBtn.SetBounds(0, (rootRow.Height - browseBtn.Height) / 2, browseBtn.Width, browseBtn.Height);
                _rootInput.SetBounds(browseBtn.Right + 8, (rootRow.Height - _rootInput.Height) / 2, Math.Max(120, rootRow.Width - browseBtn.Width - 8), _rootInput.Height);
            };

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 46,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0, FaxTheme.Space2, 0, 0)
            };

            _backupNowBtn = new UiButton
            {
                Text = "نسخ احتياطي الآن",
                LoadingText = "جارٍ النسخ الاحتياطي...",
                Variant = UiButtonVariant.Primary,
                Width = 160,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, 8, 0)
            };
            _backupNowBtn.Click += async (_, _) => await RunBackupNowAsync();

            _saveRootBtn = new UiButton
            {
                Text = "حفظ المسار",
                Variant = UiButtonVariant.Outline,
                Width = 110,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, 8, 0)
            };
            _saveRootBtn.Click += (_, _) => SaveRootFromInput(showToast: true);

            _scheduleBtn = new UiButton
            {
                Text = "الجدولة اليومية (02:00)",
                Variant = UiButtonVariant.Outline,
                Width = 190,
                Height = FaxTheme.CompactControlHeight,
                Margin = new Padding(0, 0, 8, 0)
            };
            _scheduleBtn.Click += async (_, _) => await ScheduleTaskAsync();

            actions.Controls.Add(_backupNowBtn);
            actions.Controls.Add(_saveRootBtn);
            actions.Controls.Add(_scheduleBtn);

            configCard.Controls.Add(actions);
            configCard.Controls.Add(rootRow);
            configCard.Controls.Add(rootLabel);

            var chainsCard = new UiCard
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(FaxTheme.Space3)
            };

            var chainsTitle = new Label
            {
                Dock = DockStyle.Top,
                Height = 30,
                Font = FaxTheme.HeadingSm,
                ForeColor = FaxTheme.Foreground,
                Text = "السلاسل الاحتياطية المحفوظة"
            };

            _chainsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = FaxTheme.Surface,
                Padding = new Padding(0, 4, 0, 0)
            };
            _chainsPanel.Resize += (_, _) => ResizeChainRows();

            chainsCard.Controls.Add(_chainsPanel);
            chainsCard.Controls.Add(chainsTitle);

            var spacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Color.Transparent };

            Controls.Add(chainsCard);
            Controls.Add(spacer);
            Controls.Add(configCard);
            Controls.Add(stats);
            Controls.Add(_banner);
            Controls.Add(header);

            Shown += async (_, _) => await LoadAsync();
        }

        private async Task LoadAsync()
        {
            _banner.Clear();
            try
            {
                _config = BackupConfig.Load();
            }
            catch
            {
                _config = new BackupConfig();
            }

            _rootInput.Text = _config.BackupRoot ?? string.Empty;

            try
            {
                if (string.IsNullOrWhiteSpace(_config.DataDir) || string.IsNullOrWhiteSpace(_config.BaseDir))
                {
                    var paths = await BackupRunner.DiscoverServerPathsAsync(_services.Db);
                    if (!string.IsNullOrWhiteSpace(paths.DataDir))
                        _config.DataDir = paths.DataDir!;
                    if (!string.IsNullOrWhiteSpace(paths.BaseDir))
                        _config.BaseDir = paths.BaseDir!;
                }

                _config.ResolveMariaBackupPath();
                if (!string.IsNullOrWhiteSpace(_config.BackupRoot))
                {
                    try
                    {
                        _config.Save();
                    }
                    catch
                    {
                        // Saving optional; path may be read-only outside admin context.
                    }
                }
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Warning, "تعذر قراءة مسارات خادم MariaDB تلقائياً: " + ex.Message);
            }

            Render();
        }

        private void BrowseRoot()
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "اختر مجلد النسخ الاحتياطي على القرص الخارجي",
                ShowNewFolderButton = true
            };

            if (!string.IsNullOrWhiteSpace(_rootInput.Text) && Directory.Exists(_rootInput.Text.Trim()))
                dlg.SelectedPath = _rootInput.Text.Trim();

            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _rootInput.Text = dlg.SelectedPath;
                SaveRootFromInput(showToast: true);
            }
        }

        private bool SaveRootFromInput(bool showToast)
        {
            var root = _rootInput.Text.Trim();
            if (root.Length == 0)
            {
                _banner.ShowMessage(UiBannerKind.Danger, "حدد مجلد النسخ الاحتياطي أولاً.");
                return false;
            }

            _config.BackupRoot = root;
            _config.ResolveMariaBackupPath();
            try
            {
                _config.Save();
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, "تعذر حفظ إعدادات النسخ الاحتياطي: " + ex.Message);
                return false;
            }

            if (showToast)
                UiToast.ShowToast(this, "تم حفظ مسار النسخ الاحتياطي.");

            Render();
            return true;
        }

        private void Render()
        {
            _banner.Clear();
            _chainRows.Clear();
            _chainsPanel.Controls.Clear();

            var root = _config.BackupRoot?.Trim() ?? string.Empty;
            if (root.Length == 0)
            {
                _banner.ShowMessage(UiBannerKind.Warning, "لم يتم تحديد مجلد النسخ الاحتياطي بعد. اختر مجلداً على قرص خارجي ثم اضغط حفظ المسار.");
                _lastSuccessCard.Value = "—";
                _kindCard.Value = "—";
                _chainsCard.Value = "0";
                _nextPlanCard.Value = "—";
                return;
            }

            if (!Directory.Exists(root))
            {
                _banner.ShowMessage(
                    UiBannerKind.Danger,
                    $"مجلد النسخ الاحتياطي غير متاح: {root}. تأكد من توصيل القرص الخارجي ومن صحة المسار.");
                _lastSuccessCard.Value = "—";
                _kindCard.Value = "—";
                _chainsCard.Value = "0";
                _nextPlanCard.Value = "—";
                return;
            }

            var manifest = BackupManifest.Load(root);
            var chains = BackupPlanner.BuildChains(manifest.Backups);

            if (manifest.LastAttemptSucceeded == false)
            {
                var detail = string.IsNullOrWhiteSpace(manifest.LastError) ? "راجع السجلات." : manifest.LastError!;
                _banner.ShowMessage(
                    UiBannerKind.Warning,
                    $"فشلت آخر محاولة نسخ احتياطي ({manifest.LastAttemptAt:yyyy-MM-dd HH:mm}): {detail}");
            }
            else if (manifest.LastRestoreSucceeded == false)
            {
                var detail = string.IsNullOrWhiteSpace(manifest.LastRestoreError) ? "راجع السجلات." : manifest.LastRestoreError!;
                _banner.ShowMessage(UiBannerKind.Warning, $"فشلت آخر محاولة استعادة: {detail}");
            }
            else if (string.IsNullOrWhiteSpace(_config.DataDir) || !Directory.Exists(_config.DataDir))
            {
                _banner.ShowMessage(UiBannerKind.Warning, "تعذر تحديد مجلد بيانات MariaDB. أعد تشغيل التطبيق بصلاحيات كافية.");
            }
            else if (string.IsNullOrWhiteSpace(_config.ResolveMariaBackupPath()) || !File.Exists(_config.ResolveMariaBackupPath()))
            {
                _banner.ShowMessage(UiBannerKind.Warning, "لم يتم العثور على أداة mariabackup.exe. تحقق من تثبيت MariaDB.");
            }

            _lastSuccessCard.Value = manifest.LastSuccessAt.HasValue
                ? manifest.LastSuccessAt.Value.ToString("yyyy-MM-dd")
                : "لا يوجد";

            var kind = manifest.LastAttemptFolder != null && manifest.LastAttemptFolder.StartsWith("inc", StringComparison.OrdinalIgnoreCase)
                ? "تزايدية"
                : manifest.LastAttemptFolder != null
                    ? "كاملة"
                    : "—";
            _kindCard.Value = kind;
            _chainsCard.Value = chains.Count.ToString();

            var plan = BackupPlanner.Next(manifest.Backups, DateTime.Now);
            _nextPlanCard.Value = plan.Kind == BackupKind.Full ? "كاملة" : "تزايدية";

            if (chains.Count == 0)
            {
                var empty = new Label
                {
                    Width = Math.Max(400, _chainsPanel.ClientSize.Width - 24),
                    Height = 60,
                    Font = FaxTheme.Body,
                    ForeColor = FaxTheme.MutedForeground,
                    Text = "لا توجد نسخ احتياطية محفوظة حتى الآن. اضغط «نسخ احتياطي الآن» لإنشاء أول نسخة كاملة.",
                    TextAlign = ContentAlignment.MiddleCenter
                };
                _chainsPanel.Controls.Add(empty);
                return;
            }

            foreach (var chain in chains.AsEnumerable().Reverse())
                AddChainRow(chain);

            ResizeChainRows();
        }

        private void AddChainRow(IReadOnlyList<BackupInfo> chain)
        {
            var full = chain[0];
            var incrementals = chain.Count - 1;
            var allPresent = chain.All(b => Directory.Exists(Path.Combine(_config.BackupRoot.Trim(), b.Folder)));

            var row = new UiCard
            {
                Height = 78,
                Width = Math.Max(400, _chainsPanel.ClientSize.Width - 24),
                Padding = new Padding(FaxTheme.Space3),
                Margin = new Padding(0, 0, 0, 8)
            };

            var info = new Label
            {
                Dock = DockStyle.Fill,
                Font = FaxTheme.Body,
                ForeColor = FaxTheme.Foreground,
                Text = $"نسخة كاملة: {full.Folder}  —  {full.TakenAt:yyyy-MM-dd HH:mm}\n" +
                       $"النسخ التزايدية: {incrementals}",
                TextAlign = ContentAlignment.MiddleLeft
            };

            var badge = new UiBadge
            {
                Dock = DockStyle.Right,
                Width = 110,
                Height = 28,
                Status = allPresent ? SemanticStatus.Connected : SemanticStatus.Disconnected,
                Text = allPresent ? "سلسلة سليمة" : "مجلد مفقود"
            };

            var restoreBtn = new UiButton
            {
                Text = "استعادة",
                Variant = UiButtonVariant.Outline,
                Width = 110,
                Height = FaxTheme.CompactControlHeight,
                Dock = DockStyle.None,
                Enabled = allPresent
            };
            restoreBtn.Click += async (_, _) => await RestoreChainAsync(chain);

            row.Controls.Add(info);
            row.Controls.Add(badge);
            row.Controls.Add(restoreBtn);

            // The badge text is longer than a standard label; widen it.
            badge.Width = 130;

            _chainRows.Add(row);
            _chainsPanel.Controls.Add(row);
        }

        private void ResizeChainRows()
        {
            var width = Math.Max(400, _chainsPanel.ClientSize.Width - 24);
            foreach (var row in _chainRows)
                row.Width = width;
        }

        private async Task RunBackupNowAsync()
        {
            if (_busy)
                return;

            if (!SaveRootFromInput(showToast: false))
                return;

            var toolPath = ResolveBackupToolPath();
            if (toolPath == null)
            {
                _banner.ShowMessage(UiBannerKind.Danger, "أداة النسخ الاحتياطي (FaxTracker.BackupTool.exe) غير موجودة بجوار التطبيق.");
                return;
            }

            if (!Directory.Exists(_config.BackupRoot.Trim()))
            {
                _banner.ShowMessage(UiBannerKind.Danger, "مجلد النسخ الاحتياطي غير متاح. تأكد من توصيل القرص الخارجي.");
                return;
            }

            _busy = true;
            _backupNowBtn.IsLoading = true;
            _banner.ShowMessage(UiBannerKind.Info, "جارٍ تنفيذ النسخ الاحتياطي... قد يستغرق ذلك بعض الوقت.");
            try
            {
                var outcome = await Task.Run(() => RunProcessCapture(toolPath, "backup"));
                var manifest = BackupManifest.Load(_config.BackupRoot.Trim());

                if (outcome.ExitCode == 0)
                {
                    await WriteAuditAsync(
                        AuditAction.Backup,
                        new { folder = manifest.LastSuccessFolder, kind = manifest.LastAttemptKind, at = manifest.LastSuccessAt });
                    UiToast.ShowToast(this, "تم إنشاء النسخة الاحتياطية بنجاح.");
                }
                else
                {
                    var error = manifest.LastAttemptSucceeded == false && !string.IsNullOrWhiteSpace(manifest.LastError)
                        ? manifest.LastError!
                        : (string.IsNullOrWhiteSpace(outcome.Error) ? outcome.Output : outcome.Error);
                    _banner.ShowMessage(
                        UiBannerKind.Danger,
                        "فشل النسخ الاحتياطي: " + (string.IsNullOrWhiteSpace(error) ? "راجع سجل الأداة." : error.Trim()));
                }
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
            }
            finally
            {
                _busy = false;
                if (!IsDisposed)
                {
                    _backupNowBtn.IsLoading = false;
                    Render();
                }
            }
        }

        private async Task RestoreChainAsync(IReadOnlyList<BackupInfo> chain)
        {
            if (_busy || chain.Count == 0)
                return;

            var full = chain[0];
            var dateText = full.TakenAt.ToString("yyyy-MM-dd");
            var confirmed = UiConfirmDialog.Show(
                this,
                "تأكيد استعادة النسخة الاحتياطية",
                $"سيتم إيقاف خدمة قاعدة البيانات واستبدال جميع البيانات الحالية بالنسخة المؤرخة {dateText} " +
                $"({chain.Count - 1} نسخة تزايدية).\n\nأي تغييرات بعد هذا التاريخ ستُفقد ولا يمكن التراجع. هل تريد المتابعة؟",
                danger: true);
            if (!confirmed)
                return;

            var toolPath = ResolveBackupToolPath();
            if (toolPath == null)
            {
                _banner.ShowMessage(UiBannerKind.Danger, "أداة النسخ الاحتياطي (FaxTracker.BackupTool.exe) غير موجودة بجوار التطبيق.");
                return;
            }

            var toolExe = toolPath;
            _busy = true;
            _banner.ShowMessage(UiBannerKind.Warning, "جارٍ طلب صلاحيات المسؤول وتنفيذ الاستعادة...");
            try
            {
                var exitCode = await Task.Run(() => RunProcessElevated(toolExe, $"restore {dateText}"));
                if (exitCode == -1223)
                {
                    _banner.ShowMessage(UiBannerKind.Warning, "تم إلغاء طلب صلاحيات المسؤول. لم تتم الاستعادة.");
                    return;
                }

                var manifest = BackupManifest.Load(_config.BackupRoot.Trim());
                if (exitCode == 0)
                {
                    await WriteAuditAsync(
                        AuditAction.Restore,
                        new { targetDate = dateText, folder = full.Folder, at = manifest.LastRestoreAt });
                    UiDialog.ShowSuccess(
                        this,
                        "تمت الاستعادة",
                        $"تمت استعادة النسخة الاحتياطية بتاريخ {dateText} بنجاح.\nأعد تشغيل تطبيق المكتب لتحديث الاتصال بقاعدة البيانات.");
                }
                else
                {
                    var error = !string.IsNullOrWhiteSpace(manifest.LastRestoreError)
                        ? manifest.LastRestoreError!
                        : "راجع سجل الاستعادة في مجلد النسخ الاحتياطي.";
                    _banner.ShowMessage(UiBannerKind.Danger, "فشلت الاستعادة: " + error);
                }
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
            }
            finally
            {
                _busy = false;
                if (!IsDisposed)
                    Render();
            }
        }

        private async Task ScheduleTaskAsync()
        {
            if (_busy)
                return;

            var toolPath = ResolveBackupToolPath();
            if (toolPath == null)
            {
                _banner.ShowMessage(UiBannerKind.Danger, "أداة النسخ الاحتياطي (FaxTracker.BackupTool.exe) غير موجودة بجوار التطبيق.");
                return;
            }

            _busy = true;
            try
            {
                var exitCode = await Task.Run(() => RunProcessElevated(toolPath, "schedule"));
                if (exitCode == -1223)
                {
                    _banner.ShowMessage(UiBannerKind.Warning, "تم إلغاء طلب صلاحيات المسؤول.");
                }
                else if (exitCode == 0)
                {
                    UiToast.ShowToast(this, "تم تفعيل الجدولة اليومية للنسخ الاحتياطي (02:00).");
                }
                else
                {
                    _banner.ShowMessage(UiBannerKind.Danger, "تعذر إنشاء المهمة المجدولة للنسخ الاحتياطي.");
                }
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
                _banner.ShowMessage(UiBannerKind.Danger, AsyncRunner.ToArabicErrorMessage(ex));
            }
            finally
            {
                _busy = false;
            }
        }

        private async Task WriteAuditAsync(AuditAction action, object details)
        {
            try
            {
                using var conn = await _services.Db.OpenAsync();
                using var tx = await conn.BeginTransactionAsync();
                await _services.Audit.WriteAsync(tx, action, "backup", null, details, actorOverride: null);
                await tx.CommitAsync();
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
            }
        }

        private static string? ResolveBackupToolPath()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var candidates = new List<string>
            {
                Path.Combine(baseDir, "FaxTracker.BackupTool.exe"),
                Path.Combine(baseDir, "BackupTool", "FaxTracker.BackupTool.exe"),
                Path.Combine(baseDir, "..", "BackupTool", "FaxTracker.BackupTool.exe")
            };

            var current = new DirectoryInfo(baseDir);
            for (var i = 0; i < 6 && current != null; i++, current = current.Parent)
            {
                candidates.Add(Path.Combine(current.FullName, "src", "BackupTool", "bin", "Release", "net48", "FaxTracker.BackupTool.exe"));
                candidates.Add(Path.Combine(current.FullName, "src", "BackupTool", "bin", "Debug", "net48", "FaxTracker.BackupTool.exe"));
            }

            foreach (var candidate in candidates)
            {
                try
                {
                    var full = Path.GetFullPath(candidate);
                    if (File.Exists(full))
                        return full;
                }
                catch
                {
                    // Ignore malformed candidate paths.
                }
            }

            return null;
        }

        private static (int ExitCode, string Output, string Error) RunProcessCapture(string exe, string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(psi);
            if (process == null)
                return (-1, string.Empty, "تعذر بدء أداة النسخ الاحتياطي.");

            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, stdout, stderr);
        }

        private static int RunProcessElevated(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                using var process = Process.Start(psi);
                if (process == null)
                    return -1;
                process.WaitForExit();
                return process.ExitCode;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return -1223;
            }
        }
    }
}

