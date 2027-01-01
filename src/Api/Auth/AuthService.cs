using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Contracts;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;

namespace FaxTracker.Api.Auth
{
    public sealed record AuthenticatedUser(
        int UserId,
        string Username,
        string Role,
        Branch? Branch);

    public sealed class AuthService
    {
        private readonly Db _db;
        private readonly AuditRepository _audit;
        private readonly TimeSpan _sessionLifetime;

        public AuthService(Db db, AuditRepository audit, int sessionLifetimeHours = 12)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
            _sessionLifetime = TimeSpan.FromHours(sessionLifetimeHours > 0 ? sessionLifetimeHours : 12);
        }

        public static string HashToken(string rawToken)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        public async Task EnsureBootstrapAdminAsync(string username, string password, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
                return;

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var exists = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM app_users WHERE role = 'admin';",
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (exists > 0)
                return;

            var hash = PasswordHasher.Hash(password);
            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"INSERT IGNORE INTO app_users (username, password_hash, role, branch_id, is_active)
                      VALUES (@username, @hash, 'admin', NULL, 1);",
                    new { username = username.Trim(), hash },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<LoginResponse> LoginAsync(
            string username,
            string password,
            string? machineName,
            CancellationToken cancellationToken = default)
        {
            var normalizedUser = (username ?? string.Empty).Trim();
            if (normalizedUser.Length == 0 || string.IsNullOrEmpty(password))
                throw new UnauthorizedAccessException("اسم المستخدم أو كلمة المرور غير صحيحة.");

            var effectiveMachine = string.IsNullOrWhiteSpace(machineName) ? "unknown" : machineName.Trim();

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            const string userSelect = @"SELECT
                        u.id AS Id,
                        u.username AS Username,
                        u.password_hash AS PasswordHash,
                        u.role AS Role,
                        u.branch_id AS BranchId,
                        u.is_active AS IsActive,
                        b.name AS BranchName,
                        b.db_username AS BranchDbUsername,
                        b.is_active AS BranchIsActive
                      FROM app_users u
                      LEFT JOIN branches b ON b.id = u.branch_id
                      ";

            var user = await conn.QuerySingleOrDefaultAsync<UserRow>(
                new CommandDefinition(
                    userSelect + "WHERE u.username = @username LIMIT 1;",
                    new { username = normalizedUser },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (user == null || !PasswordHasher.Verify(password, user.PasswordHash))
            {
                // Branch names are unique, so branch users can also sign in with their display name (e.g. Arabic branch name).
                var branchCandidates = await conn.QueryAsync<UserRow>(
                    new CommandDefinition(
                        userSelect + "WHERE u.role = 'branch' AND b.name = @username;",
                        new { username = normalizedUser },
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                var matched = branchCandidates.FirstOrDefault(c => PasswordHasher.Verify(password, c.PasswordHash));
                if (matched == null)
                    throw new UnauthorizedAccessException("اسم المستخدم أو كلمة المرور غير صحيحة.");

                user = matched;
            }

            if (!user.IsActive)
                throw new UnauthorizedAccessException("الحساب معطل أو غير مصرح له. راجع مكتب المتابعة.");

            Branch? branch = null;
            if (string.Equals(user.Role, UserRoles.Branch, StringComparison.OrdinalIgnoreCase))
            {
                if (!user.BranchId.HasValue || !user.BranchIsActive.GetValueOrDefault())
                    throw new UnauthorizedAccessException("الحساب معطل أو غير مصرح له. راجع مكتب المتابعة.");

                branch = new Branch(
                    user.BranchId.Value,
                    user.BranchName ?? string.Empty,
                    user.BranchDbUsername ?? user.Username,
                    user.BranchIsActive.GetValueOrDefault());
            }

            var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');
            var tokenHash = HashToken(rawToken);
            var expiresAt = DateTime.UtcNow.Add(_sessionLifetime);

            var schemaVersion = await Migrator.GetSchemaVersionAsync(_db, cancellationToken).ConfigureAwait(false);

            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"INSERT INTO app_sessions (token_hash, user_id, machine_name, created_at, expires_at)
                      VALUES (@tokenHash, @userId, @machineName, UTC_TIMESTAMP(), @expiresAt);",
                    new { tokenHash, userId = user.Id, machineName = effectiveMachine, expiresAt },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            using (AuditRepository.UseContext(user.Username, effectiveMachine))
            {
                await _audit.WriteAsync(
                    tx,
                    AuditAction.Login,
                    branch != null ? "branch" : "session",
                    branch?.Id,
                    branch != null ? new { branch_name = branch.Name } : new { role = user.Role },
                    user.Username,
                    cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

            return new LoginResponse(rawToken, expiresAt, user.Username, user.Role, schemaVersion, branch);
        }

        public async Task<AuthenticatedUser?> ValidateTokenAsync(string rawToken, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(rawToken))
                return null;

            var tokenHash = HashToken(rawToken.Trim());
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var row = await conn.QuerySingleOrDefaultAsync<SessionUserRow>(
                new CommandDefinition(
                    @"SELECT
                        u.id AS Id,
                        u.username AS Username,
                        u.role AS Role,
                        u.branch_id AS BranchId,
                        u.is_active AS IsActive,
                        b.name AS BranchName,
                        b.db_username AS BranchDbUsername,
                        b.is_active AS BranchIsActive
                      FROM app_sessions s
                      INNER JOIN app_users u ON u.id = s.user_id
                      LEFT JOIN branches b ON b.id = u.branch_id
                      WHERE s.token_hash = @tokenHash
                        AND s.revoked_at IS NULL
                        AND s.expires_at > UTC_TIMESTAMP()
                      LIMIT 1;",
                    new { tokenHash },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (row == null || !row.IsActive)
                return null;

            Branch? branch = null;
            if (string.Equals(row.Role, UserRoles.Branch, StringComparison.OrdinalIgnoreCase))
            {
                if (!row.BranchId.HasValue || !row.BranchIsActive.GetValueOrDefault())
                    return null;

                branch = new Branch(
                    row.BranchId.Value,
                    row.BranchName ?? string.Empty,
                    row.BranchDbUsername ?? row.Username,
                    row.BranchIsActive.GetValueOrDefault());
            }

            return new AuthenticatedUser(row.Id, row.Username, row.Role, branch);
        }

        public async Task LogoutAsync(string rawToken, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(rawToken))
                return;

            var tokenHash = HashToken(rawToken.Trim());
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE app_sessions SET revoked_at = UTC_TIMESTAMP() WHERE token_hash = @tokenHash AND revoked_at IS NULL;",
                    new { tokenHash },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        private sealed class UserRow
        {
            public int Id { get; set; }
            public string Username { get; set; } = string.Empty;
            public string PasswordHash { get; set; } = string.Empty;
            public string Role { get; set; } = string.Empty;
            public int? BranchId { get; set; }
            public bool IsActive { get; set; }
            public string? BranchName { get; set; }
            public string? BranchDbUsername { get; set; }
            public bool? BranchIsActive { get; set; }
        }

        private sealed class SessionUserRow
        {
            public int Id { get; set; }
            public string Username { get; set; } = string.Empty;
            public string Role { get; set; } = string.Empty;
            public int? BranchId { get; set; }
            public bool IsActive { get; set; }
            public string? BranchName { get; set; }
            public string? BranchDbUsername { get; set; }
            public bool? BranchIsActive { get; set; }
        }
    }
}
