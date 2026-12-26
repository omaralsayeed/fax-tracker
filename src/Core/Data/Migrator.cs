using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;

namespace FaxTracker.Core.Data
{
    public static class Migrator
    {
        public const int SchemaVersion = 1;
        public const string SchemaVersionKey = "schema_version";

        public static async Task ApplyAsync(Db db, string scriptFolder, CancellationToken cancellationToken = default)
        {
            if (db == null)
                throw new ArgumentNullException(nameof(db));
            if (string.IsNullOrWhiteSpace(scriptFolder))
                throw new ArgumentException("Script folder path cannot be empty.", nameof(scriptFolder));

            var schemaScriptPath = Path.Combine(scriptFolder, "001_schema.sql");
            if (!File.Exists(schemaScriptPath))
                throw new FileNotFoundException("Schema migration script not found.", schemaScriptPath);

            using var conn = await db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var currentVersion = await ReadSchemaVersionAsync(conn).ConfigureAwait(false);

            if (currentVersion > SchemaVersion)
                throw new InvalidOperationException(
                    $"Database schema version ({currentVersion}) is newer than supported version ({SchemaVersion}).");

            if (currentVersion < 1)
            {
                await ExecuteScriptFileAsync(conn, schemaScriptPath, cancellationToken).ConfigureAwait(false);
                await SetSchemaVersionAsync(conn, 1, cancellationToken).ConfigureAwait(false);
            }
        }

        public static async Task ExecuteScriptFileAsync(Db db, string scriptPath, CancellationToken cancellationToken = default)
        {
            if (db == null)
                throw new ArgumentNullException(nameof(db));

            using var conn = await db.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ExecuteScriptFileAsync(conn, scriptPath, cancellationToken).ConfigureAwait(false);
        }

        public static async Task ExecuteScriptFileAsync(
            MySqlConnection connection,
            string scriptPath,
            CancellationToken cancellationToken = default)
        {
            if (connection == null)
                throw new ArgumentNullException(nameof(connection));
            if (string.IsNullOrWhiteSpace(scriptPath))
                throw new ArgumentException("Script path cannot be empty.", nameof(scriptPath));
            if (!File.Exists(scriptPath))
                throw new FileNotFoundException("SQL script not found.", scriptPath);

            var script = File.ReadAllText(scriptPath, Encoding.UTF8);
            var statements = SqlScriptParser.SplitStatements(script);

            foreach (var sql in statements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = sql;
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        public static async Task<int> GetSchemaVersionAsync(Db db, CancellationToken cancellationToken = default)
        {
            if (db == null)
                throw new ArgumentNullException(nameof(db));

            using var conn = await db.OpenAsync(cancellationToken).ConfigureAwait(false);
            return await ReadSchemaVersionAsync(conn).ConfigureAwait(false);
        }

        private static async Task<int> ReadSchemaVersionAsync(MySqlConnection conn)
        {
            var tableExists = await conn.ExecuteScalarAsync<int>(
                @"SELECT COUNT(*)
                  FROM information_schema.tables
                  WHERE table_schema = DATABASE()
                    AND table_name = 'settings';").ConfigureAwait(false);

            if (tableExists == 0)
                return 0;

            var raw = await conn.ExecuteScalarAsync<byte[]>(
                "SELECT `value` FROM settings WHERE `key` = @key;",
                new { key = SchemaVersionKey }).ConfigureAwait(false);

            if (raw == null || raw.Length == 0)
                return 0;

            var text = Encoding.UTF8.GetString(raw).Trim();
            return int.TryParse(text, out var version) ? version : 0;
        }

        private static Task SetSchemaVersionAsync(MySqlConnection conn, int version, CancellationToken cancellationToken)
        {
            var bytes = Encoding.UTF8.GetBytes(version.ToString());
            var command = new CommandDefinition(
                @"INSERT INTO settings (`key`, `value`)
                  VALUES (@key, @value)
                  ON DUPLICATE KEY UPDATE `value` = @value;",
                new { key = SchemaVersionKey, value = bytes },
                cancellationToken: cancellationToken);

            return conn.ExecuteAsync(command);
        }
    }
}
