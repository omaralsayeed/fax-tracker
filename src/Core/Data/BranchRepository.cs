using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Models;
using MySqlConnector;

namespace FaxTracker.Core.Data
{
    public sealed class BranchRepository
    {
        private readonly Db _db;
        private readonly AccountRepository _accounts;
        private readonly AuditRepository _audit;

        public BranchRepository(Db db, AccountRepository accounts, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _accounts = accounts ?? throw new ArgumentNullException(nameof(accounts));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<int> AddAsync(
            string name,
            string username,
            string password,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("اسم الفرع مطلوب.", nameof(name));

            var trimmedName = name.Trim();
            AccountRepository.ValidateUsername(username);
            AccountRepository.ValidatePassword(password);

            // Check uniqueness before issuing DDL (CREATE USER commits implicitly).
            using (var checkConn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false))
            {
                var exists = await checkConn.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        "SELECT COUNT(*) FROM branches WHERE name = @name OR db_username = @username;",
                        new { name = trimmedName, username },
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (exists > 0)
                    throw new InvalidOperationException("اسم الفرع أو اسم المستخدم مستخدم بالفعل.");
            }

            await _accounts.CreateBranchAccountAsync(username, password, cancellationToken).ConfigureAwait(false);

            try
            {
                using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
                using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

                var id = await conn.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        @"INSERT INTO branches (name, db_username, is_active)
                          VALUES (@name, @username, 1);
                          SELECT LAST_INSERT_ID();",
                        new { name = trimmedName, username },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    AuditAction.SettingsChange,
                    "branch",
                    id,
                    new
                    {
                        operation = "add",
                        name = trimmedName,
                        db_username = username,
                        is_active = true
                    },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);

                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return id;
            }
            catch
            {
                try
                {
                    await _accounts.DropAccountAsync(username, CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    // Preserve original error.
                }
                throw;
            }
        }

        public async Task SetActiveAsync(int id, bool active, CancellationToken cancellationToken = default)
        {
            Branch existing;
            using (var checkConn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false))
            {
                existing = await checkConn.QuerySingleOrDefaultAsync<Branch>(
                    new CommandDefinition(
                        @"SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive
                          FROM branches
                          WHERE id = @id;",
                        new { id },
                        cancellationToken: cancellationToken)).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("الفرع غير موجود.");
            }

            if (existing.IsActive == active)
                return;

            // Lock/unlock DB account first so a failed ALTER USER never leaves state out of sync.
            await _accounts.SetLockedAsync(existing.DbUsername, locked: !active, cancellationToken).ConfigureAwait(false);

            try
            {
                using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
                using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "UPDATE branches SET is_active = @active WHERE id = @id;",
                        new { id, active },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    AuditAction.SettingsChange,
                    "branch",
                    id,
                    new
                    {
                        operation = active ? "enable" : "disable",
                        name = existing.Name,
                        is_active = new { old = existing.IsActive, @new = active }
                    },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);

                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                try
                {
                    await _accounts.SetLockedAsync(existing.DbUsername, locked: !existing.IsActive, CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    // Preserve original error.
                }
                throw;
            }
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            Branch existing;
            using (var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false))
            using (var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
            {
                existing = await conn.QuerySingleOrDefaultAsync<Branch>(
                    new CommandDefinition(
                        @"SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive
                          FROM branches
                          WHERE id = @id
                          FOR UPDATE;",
                        new { id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("الفرع غير موجود.");

                var faxCount = await conn.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        "SELECT COUNT(*) FROM fax_recipients WHERE branch_id = @id;",
                        new { id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (faxCount > 0)
                    throw new InvalidOperationException("لا يمكن حذف فرع مرتبط بفاكسات.");

                var viewCount = await conn.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        "SELECT COUNT(*) FROM fax_views WHERE branch_id = @id;",
                        new { id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (viewCount > 0)
                    throw new InvalidOperationException("لا يمكن حذف فرع له سجل مشاهدات فاكسات.");

                var soldierCount = await conn.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        "SELECT COUNT(*) FROM soldiers WHERE branch_id = @id;",
                        new { id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (soldierCount > 0)
                    throw new InvalidOperationException("لا يمكن حذف فرع يحتوي على مجندين.");

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "DELETE FROM branches WHERE id = @id;",
                        new { id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    AuditAction.SettingsChange,
                    "branch",
                    id,
                    new
                    {
                        operation = "delete",
                        name = existing.Name,
                        db_username = existing.DbUsername
                    },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);

                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            await _accounts.DropAccountAsync(existing.DbUsername, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<Branch>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default)
        {
            var sql = includeInactive
                ? @"SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive
                    FROM branches
                    ORDER BY name;"
                : @"SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive
                    FROM branches
                    WHERE is_active = 1
                    ORDER BY name;";

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<Branch>(
                new CommandDefinition(sql, cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }
    }
}
