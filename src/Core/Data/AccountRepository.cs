using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;

namespace FaxTracker.Core.Data
{
    public sealed class AccountRepository
    {
        public const string BranchRoleName = "fax_branch";

        private static readonly Regex UsernamePattern = new Regex("^[a-z0-9_]{3,32}$", RegexOptions.Compiled);

        private static readonly HashSet<string> ReservedUsernames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "admin",
            "root",
            "mysql",
            "mariadb",
            "system",
            "public",
            BranchRoleName
        };

        private readonly Db _db;

        public AccountRepository(Db db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public static void ValidateUsername(string username)
        {
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("اسم المستخدم مطلوب.", nameof(username));

            if (!UsernamePattern.IsMatch(username))
                throw new ArgumentException(
                    "اسم المستخدم يجب أن يتكون من 3 إلى 32 حرفاً إنجليزياً صغيراً أو أرقاماً أو (_) فقط.",
                    nameof(username));

            if (ReservedUsernames.Contains(username))
                throw new ArgumentException($"اسم المستخدم '{username}' محجوز ولا يمكن استخدامه لفرع.", nameof(username));
        }

        public static void ValidatePassword(string password)
        {
            if (string.IsNullOrEmpty(password))
                throw new ArgumentException("كلمة المرور مطلوبة.", nameof(password));
        }

        public async Task CreateBranchAccountAsync(string username, string password, CancellationToken cancellationToken = default)
        {
            ValidateUsername(username);
            ValidatePassword(password);

            var escapedPassword = MySqlHelper.EscapeString(password);

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ExecuteNonQueryAsync(conn, $"CREATE USER '{username}'@'%' IDENTIFIED BY '{escapedPassword}';", cancellationToken).ConfigureAwait(false);
            try
            {
                await ExecuteNonQueryAsync(conn, $"GRANT {BranchRoleName} TO '{username}'@'%';", cancellationToken).ConfigureAwait(false);
                await ExecuteNonQueryAsync(conn, $"SET DEFAULT ROLE {BranchRoleName} FOR '{username}'@'%';", cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Avoid leaving a half-configured user without its role if GRANT/SET DEFAULT ROLE fails.
                try
                {
                    await ExecuteNonQueryAsync(conn, $"DROP USER IF EXISTS '{username}'@'%';", CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    // Preserve original failure.
                }
                throw;
            }
        }

        public async Task ResetPasswordAsync(string username, string password, CancellationToken cancellationToken = default)
        {
            ValidateUsername(username);
            ValidatePassword(password);

            var escapedPassword = MySqlHelper.EscapeString(password);

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ExecuteNonQueryAsync(conn, $"ALTER USER '{username}'@'%' IDENTIFIED BY '{escapedPassword}';", cancellationToken).ConfigureAwait(false);
        }

        public async Task SetLockedAsync(string username, bool locked, CancellationToken cancellationToken = default)
        {
            ValidateUsername(username);

            var clause = locked ? "ACCOUNT LOCK" : "ACCOUNT UNLOCK";

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ExecuteNonQueryAsync(conn, $"ALTER USER '{username}'@'%' {clause};", cancellationToken).ConfigureAwait(false);
        }

        public async Task DropAccountAsync(string username, CancellationToken cancellationToken = default)
        {
            ValidateUsername(username);

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ExecuteNonQueryAsync(conn, $"DROP USER IF EXISTS '{username}'@'%';", cancellationToken).ConfigureAwait(false);
        }

        private static async Task ExecuteNonQueryAsync(MySqlConnection conn, string sql, CancellationToken cancellationToken)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
