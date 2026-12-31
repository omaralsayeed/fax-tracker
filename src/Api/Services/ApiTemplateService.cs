using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;

namespace FaxTracker.Api.Services
{
    public sealed class ApiTemplateService
    {
        private readonly Db _db;
        private readonly AuditRepository _audit;

        public ApiTemplateService(Db db, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<byte[]?> GetCustomBytesAsync(TemplateType type, CancellationToken cancellationToken = default)
        {
            var key = ToDbKey(type);
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            return await conn.ExecuteScalarAsync<byte[]?>(
                new CommandDefinition(
                    "SELECT `file` FROM templates WHERE `type` = @key;",
                    new { key },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task SaveAsync(TemplateType type, byte[] docxBytes, CancellationToken cancellationToken = default)
        {
            if (docxBytes == null || docxBytes.Length == 0)
                throw new ArgumentException("ملف القالب فارغ.", nameof(docxBytes));

            var key = ToDbKey(type);
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"INSERT INTO templates (`type`, `file`, updated_at)
                      VALUES (@key, @file, NOW())
                      ON DUPLICATE KEY UPDATE `file` = @file, updated_at = NOW();",
                    new { key, file = docxBytes },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "template",
                null,
                new { type = key, size = docxBytes.Length },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task ResetAsync(TemplateType type, CancellationToken cancellationToken = default)
        {
            var key = ToDbKey(type);
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            await conn.ExecuteAsync(
                new CommandDefinition(
                    "DELETE FROM templates WHERE `type` = @key;",
                    new { key },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "template",
                null,
                new { type = key, op = "reset" },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        private static string ToDbKey(TemplateType type) => type switch
        {
            TemplateType.Fax => "fax",
            TemplateType.Presentation => "presentation",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
    }
}
