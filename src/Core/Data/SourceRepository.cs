using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Data
{
    public sealed class SourceRepository
    {
        private readonly Db _db;
        private readonly AuditRepository _audit;

        public SourceRepository(Db db, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<int> AddAsync(string name, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("اسم جهة الوارد مطلوب.", nameof(name));

            var trimmed = name.Trim();

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var exists = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM sources WHERE name = @name;",
                    new { name = trimmed },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (exists > 0)
                throw new InvalidOperationException("جهة الوارد موجودة بالفعل.");

            var id = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    @"INSERT INTO sources (name) VALUES (@name);
                      SELECT LAST_INSERT_ID();",
                    new { name = trimmed },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "source",
                id,
                new { operation = "add", name = trimmed },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return id;
        }

        public async Task RenameAsync(int id, string name, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("اسم جهة الوارد مطلوب.", nameof(name));

            var trimmed = name.Trim();

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var existing = await conn.QuerySingleOrDefaultAsync<Source>(
                new CommandDefinition(
                    "SELECT id AS Id, name AS Name FROM sources WHERE id = @id FOR UPDATE;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("جهة الوارد غير موجودة.");

            if (string.Equals(existing.Name, trimmed, StringComparison.Ordinal))
            {
                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            var duplicate = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM sources WHERE name = @name AND id <> @id;",
                    new { name = trimmed, id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (duplicate > 0)
                throw new InvalidOperationException("يوجد جهة وارد أخرى بنفس الاسم.");

            await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE sources SET name = @name WHERE id = @id;",
                    new { name = trimmed, id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            // Spec 6.8: Renaming a source updates the name on linked faxes.
            await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE faxes SET source_name = @name WHERE source_id = @id;",
                    new { name = trimmed, id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "source",
                id,
                new
                {
                    operation = "rename",
                    name = new { old = existing.Name, @new = trimmed }
                },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var existing = await conn.QuerySingleOrDefaultAsync<Source>(
                new CommandDefinition(
                    "SELECT id AS Id, name AS Name FROM sources WHERE id = @id FOR UPDATE;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("جهة الوارد غير موجودة.");

            // Spec 6.8: Deleting a source removes it from the list; old faxes keep its name.
            await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE faxes SET source_id = NULL WHERE source_id = @id;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await conn.ExecuteAsync(
                new CommandDefinition(
                    "DELETE FROM sources WHERE id = @id;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "source",
                id,
                new { operation = "delete", name = existing.Name },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<Source>> ListAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<Source>(
                new CommandDefinition(
                    "SELECT id AS Id, name AS Name FROM sources ORDER BY name;",
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }
    }
}
