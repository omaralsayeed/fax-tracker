using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Api.Auth;
using FaxTracker.Contracts;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using MySqlConnector;

namespace FaxTracker.Api.Services
{
    public sealed class ApiBranchService
    {
        private readonly Db _db;
        private readonly AuditRepository _audit;

        public ApiBranchService(Db db, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<IReadOnlyList<Branch>> ListAsync(bool includeInactive, bool hideUsernames = false, CancellationToken cancellationToken = default)
        {
            var sql = includeInactive
                ? "SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive FROM branches ORDER BY name;"
                : "SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive FROM branches WHERE is_active = 1 ORDER BY name;";

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<Branch>(new CommandDefinition(sql, cancellationToken: cancellationToken)).ConfigureAwait(false);
            return hideUsernames
                ? rows.Select(b => b with { DbUsername = string.Empty }).ToList()
                : rows.ToList();
        }

        public async Task<int> AddAsync(string name, string username, string password, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("اسم الفرع مطلوب.", nameof(name));

            var trimmedName = name.Trim();
            var trimmedUser = (username ?? string.Empty).Trim();
            AccountValidation.ValidateUsername(trimmedUser);
            AccountValidation.ValidatePassword(password);

            var passwordHash = PasswordHasher.Hash(password);

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                var branchId = await conn.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        @"INSERT INTO branches (name, db_username, is_active)
                          VALUES (@name, @username, 1);
                          SELECT LAST_INSERT_ID();",
                        new { name = trimmedName, username = trimmedUser },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        @"INSERT INTO app_users (username, password_hash, role, branch_id, is_active)
                          VALUES (@username, @passwordHash, 'branch', @branchId, 1);",
                        new { username = trimmedUser, passwordHash, branchId },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    AuditAction.SettingsChange,
                    "branch",
                    branchId,
                    new { op = "add", name = trimmedName, username = trimmedUser },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);

                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return branchId;
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw new InvalidOperationException("اسم الفرع أو اسم المستخدم مستخدم بالفعل.", ex);
            }
        }

        public async Task SetActiveAsync(int id, bool isActive, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var current = await conn.QuerySingleOrDefaultAsync<Branch>(
                new CommandDefinition(
                    "SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive FROM branches WHERE id = @id FOR UPDATE;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (current == null)
                throw new KeyNotFoundException("الفرع غير موجود.");

            await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE branches SET is_active = @isActive WHERE id = @id;",
                    new { id, isActive },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE app_users SET is_active = @isActive WHERE branch_id = @id;",
                    new { id, isActive },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (!isActive)
            {
                await conn.ExecuteAsync(
                    new CommandDefinition(
                        @"UPDATE app_sessions s
                          INNER JOIN app_users u ON u.id = s.user_id
                          SET s.revoked_at = UTC_TIMESTAMP()
                          WHERE u.branch_id = @id AND s.revoked_at IS NULL;",
                        new { id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "branch",
                id,
                new { op = isActive ? "enable" : "disable", name = current.Name, is_active = new { old = current.IsActive, @new = isActive } },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task UpdateAsync(int id, string name, string? newPassword, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("اسم الفرع مطلوب.", nameof(name));

            var trimmedName = name.Trim();
            string? passwordHash = null;
            if (!string.IsNullOrEmpty(newPassword))
            {
                AccountValidation.ValidatePassword(newPassword!);
                passwordHash = PasswordHasher.Hash(newPassword!);
            }

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var current = await conn.QuerySingleOrDefaultAsync<Branch>(
                new CommandDefinition(
                    "SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive FROM branches WHERE id = @id FOR UPDATE;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (current == null)
                throw new KeyNotFoundException("الفرع غير موجود.");

            try
            {
                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "UPDATE branches SET name = @name WHERE id = @id;",
                        new { id, name = trimmedName },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (passwordHash != null)
                {
                    var updated = await conn.ExecuteAsync(
                        new CommandDefinition(
                            "UPDATE app_users SET password_hash = @passwordHash WHERE branch_id = @id;",
                            new { id, passwordHash },
                            transaction: tx,
                            cancellationToken: cancellationToken)).ConfigureAwait(false);

                    if (updated == 0)
                    {
                        await conn.ExecuteAsync(
                            new CommandDefinition(
                                @"INSERT INTO app_users (username, password_hash, role, branch_id, is_active)
                                  VALUES (@username, @passwordHash, 'branch', @id, @isActive);",
                                new { username = current.DbUsername, passwordHash, id, isActive = current.IsActive },
                                transaction: tx,
                                cancellationToken: cancellationToken)).ConfigureAwait(false);
                    }

                    await conn.ExecuteAsync(
                        new CommandDefinition(
                            @"UPDATE app_sessions s
                              INNER JOIN app_users u ON u.id = s.user_id
                              SET s.revoked_at = UTC_TIMESTAMP()
                              WHERE u.branch_id = @id AND s.revoked_at IS NULL;",
                            new { id },
                            transaction: tx,
                            cancellationToken: cancellationToken)).ConfigureAwait(false);
                }

                await _audit.WriteAsync(
                    tx,
                    AuditAction.SettingsChange,
                    "branch",
                    id,
                    new
                    {
                        op = "update",
                        name = new { old = current.Name, @new = trimmedName },
                        password_changed = passwordHash != null
                    },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);

                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw new InvalidOperationException("اسم الفرع مستخدم بالفعل.", ex);
            }
        }

        public async Task ResetPasswordAsync(int branchId, string newPassword, CancellationToken cancellationToken = default)
        {
            AccountValidation.ValidatePassword(newPassword);
            var passwordHash = PasswordHasher.Hash(newPassword);

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var branch = await conn.QuerySingleOrDefaultAsync<Branch>(
                new CommandDefinition(
                    "SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive FROM branches WHERE id = @branchId FOR UPDATE;",
                    new { branchId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (branch == null)
                throw new KeyNotFoundException("الفرع غير موجود.");

            var updated = await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE app_users SET password_hash = @passwordHash WHERE branch_id = @branchId;",
                    new { branchId, passwordHash },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (updated == 0)
            {
                await conn.ExecuteAsync(
                    new CommandDefinition(
                        @"INSERT INTO app_users (username, password_hash, role, branch_id, is_active)
                          VALUES (@username, @passwordHash, 'branch', @branchId, @isActive);",
                        new { username = branch.DbUsername, passwordHash, branchId, isActive = branch.IsActive },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"UPDATE app_sessions s
                      INNER JOIN app_users u ON u.id = s.user_id
                      SET s.revoked_at = UTC_TIMESTAMP()
                      WHERE u.branch_id = @branchId AND s.revoked_at IS NULL;",
                    new { branchId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "branch",
                branchId,
                new { op = "reset_password", name = branch.Name, username = branch.DbUsername },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var branch = await conn.QuerySingleOrDefaultAsync<Branch>(
                new CommandDefinition(
                    "SELECT id AS Id, name AS Name, db_username AS DbUsername, is_active AS IsActive FROM branches WHERE id = @id FOR UPDATE;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (branch == null)
                throw new KeyNotFoundException("الفرع غير موجود.");

            var faxCount = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM fax_recipients WHERE branch_id = @id;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (faxCount > 0)
                throw new InvalidOperationException("لا يمكن حذف فرع مرتبط بفاكسات. يمكنك تعطيله بدلاً من ذلك.");

            await conn.ExecuteAsync(
                new CommandDefinition("DELETE FROM branches WHERE id = @id;", new { id }, transaction: tx, cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "branch",
                id,
                new { op = "delete", name = branch.Name, username = branch.DbUsername },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
