using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using Microsoft.Win32;

namespace FaxTracker.ClientApp
{
    /// <summary>
    /// Polls <see cref="BranchApiGateway.NewSinceAsync"/> for new faxes assigned to this branch.
    /// The watermark (last seen recipient id) is persisted per branch so a restart never
    /// re-notifies old rows. If the server is unreachable the watermark is left untouched.
    /// </summary>
    internal sealed class Notifier : IDisposable
    {
        private static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(10);

        private readonly BranchApiGateway _gateway;
        private readonly int _branchId;
        private readonly string _watermarkPath;
        private readonly System.Windows.Forms.Timer _timer;
        private bool _checking;

        public Notifier(BranchApiGateway gateway, int branchId)
            : this(gateway, branchId, DefaultWatermarkPath(branchId), DefaultInterval)
        {
        }

        internal Notifier(BranchApiGateway gateway, int branchId, string watermarkPath, TimeSpan interval)
        {
            _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
            _branchId = branchId;
            _watermarkPath = watermarkPath ?? throw new ArgumentNullException(nameof(watermarkPath));
            Interval = interval;

            _timer = new System.Windows.Forms.Timer
            {
                Interval = Math.Max(1000, (int)interval.TotalMilliseconds)
            };
            _timer.Tick += async (_, _) =>
            {
                try
                {
                    await CheckAsync();
                }
                catch (Exception ex)
                {
                    Error?.Invoke(ex);
                }
            };
        }

        public TimeSpan Interval { get; }

        /// <summary>Raised once per check when new fax rows arrived, with all new rows.</summary>
        public event Action<IReadOnlyList<NewFaxNotification>>? NewFaxes;

        /// <summary>Raised when a scheduled check fails (connectivity or database).</summary>
        public event Action<Exception>? Error;

        public void Start()
        {
            if (!_timer.Enabled)
                _timer.Start();
        }

        public void Stop() => _timer.Stop();

        /// <summary>
        /// Checks for new rows. First run records the current highest recipient id without
        /// notifying; later runs notify once with the fresh rows and advance the watermark.
        /// </summary>
        public async Task CheckAsync(CancellationToken cancellationToken = default)
        {
            if (_checking)
                return;

            _checking = true;
            try
            {
                var saved = LoadWatermark();
                var rows = await _gateway.NewSinceAsync(saved ?? 0, cancellationToken).ConfigureAwait(false);

                if (!saved.HasValue)
                {
                    var firstMax = rows.Count > 0 ? rows.Max(r => r.RecipientId) : 0;
                    SaveWatermark(firstMax);
                    return;
                }

                if (rows == null || rows.Count == 0)
                    return;

                var fresh = rows
                    .Where(r => r.RecipientId > saved.Value)
                    .OrderBy(r => r.RecipientId)
                    .ToList();

                if (fresh.Count == 0)
                    return;

                SaveWatermark(fresh[fresh.Count - 1].RecipientId);
                NewFaxes?.Invoke(fresh);
            }
            finally
            {
                _checking = false;
            }
        }

        private long? LoadWatermark()
        {
            try
            {
                if (!File.Exists(_watermarkPath))
                    return null;

                var text = File.ReadAllText(_watermarkPath).Trim();
                return long.TryParse(text, out var value) && value >= 0 ? value : (long?)null;
            }
            catch
            {
                return null;
            }
        }

        private void SaveWatermark(long value)
        {
            try
            {
                var dir = Path.GetDirectoryName(_watermarkPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var temp = _watermarkPath + ".tmp";
                File.WriteAllText(temp, value.ToString());
                if (File.Exists(_watermarkPath))
                    File.Delete(_watermarkPath);
                File.Move(temp, _watermarkPath);
            }
            catch (Exception ex)
            {
                AsyncRunner.LogException(ex);
            }
        }

        private static string DefaultWatermarkPath(int branchId) => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FaxTracker",
            $"watermark-{branchId}.txt");

        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
        }
    }

    /// <summary>
    /// Registers/unregisters the client under HKCU Run so it starts with Windows in the tray.
    /// </summary>
    internal static class StartupRegistration
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "FaxTrackerClient";

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
                var value = key?.GetValue(ValueName) as string;
                return !string.IsNullOrWhiteSpace(value);
            }
            catch
            {
                return false;
            }
        }

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
                if (key == null)
                    return false;

                if (enabled)
                {
                    var exe = Application.ExecutablePath;
                    if (string.IsNullOrWhiteSpace(exe))
                        return false;
                    key.SetValue(ValueName, $"\"{exe}\" --tray", RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                }

                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
