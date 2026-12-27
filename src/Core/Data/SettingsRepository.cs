using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Data
{
    public sealed class SettingsRepository
    {
        public const string LogoKey = "logo";
        public const string ReminderMinutesKey = "reminder_minutes";

        private readonly Db _db;
        private readonly AuditRepository _audit;

        public SettingsRepository(Db db, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("مفتاح الإعداد مطلوب.", nameof(key));

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            return await conn.ExecuteScalarAsync<byte[]?>(
                new CommandDefinition(
                    "SELECT `value` FROM settings WHERE `key` = @key;",
                    new { key = key.Trim() },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task SetAsync(string key, byte[] value, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("مفتاح الإعداد مطلوب.", nameof(key));
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            var trimmedKey = key.Trim();

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"INSERT INTO settings (`key`, `value`)
                      VALUES (@key, @value)
                      ON DUPLICATE KEY UPDATE `value` = @value;",
                    new { key = trimmedKey, value },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "settings",
                null,
                new { key = trimmedKey, size = value.Length },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<int> GetReminderMinutesAsync(CancellationToken cancellationToken = default)
        {
            var raw = await GetAsync(ReminderMinutesKey, cancellationToken).ConfigureAwait(false);
            if (raw == null || raw.Length == 0)
                return 30;

            var text = Encoding.UTF8.GetString(raw).Trim();
            return int.TryParse(text, out var minutes) && minutes >= 0 ? minutes : 30;
        }

        public Task SetReminderMinutesAsync(int minutes, CancellationToken cancellationToken = default)
        {
            if (minutes < 0 || minutes > 1440)
                throw new ArgumentOutOfRangeException(nameof(minutes), "مدة التذكير يجب أن تكون بين 0 و 1440 دقيقة.");

            return SetAsync(ReminderMinutesKey, Encoding.UTF8.GetBytes(minutes.ToString()), cancellationToken);
        }
    }
}
