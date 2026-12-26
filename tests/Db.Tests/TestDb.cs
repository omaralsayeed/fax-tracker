using System;
using System.IO;
using System.Threading.Tasks;
using FaxTracker.Core.Data;
using MySqlConnector;
using CoreDb = FaxTracker.Core.Data.Db;

namespace FaxTracker.Db.Tests
{
    /// <summary>
    /// Creates an isolated throwaway database per test class/instance using the server connection string
    /// provided by the FAX_TRACKER_TEST_DB environment variable (must point to a DBA/root account on a
    /// local test MariaDB instance with no hardcoded credentials).
    /// </summary>
    public sealed class TestDb : IAsyncDisposable
    {
        public const string ConnectionStringEnvVar = "FAX_TRACKER_TEST_DB";

        private readonly string _adminServerConnectionString;
        private readonly string _dbName;

        public TestDb(string adminServerConnectionString, string dbName)
        {
            _adminServerConnectionString = adminServerConnectionString;
            _dbName = dbName;
            Db = new CoreDb(BuildDatabaseConnectionString(adminServerConnectionString, dbName));
            ScriptFolder = Path.Combine(AppContext.BaseDirectory, "db");
        }

        public CoreDb Db { get; }

        public string DatabaseName => _dbName;

        public string ScriptFolder { get; }

        public static string? GetConfiguredConnectionString()
        {
            var value = Environment.GetEnvironmentVariable(ConnectionStringEnvVar);
            return string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
        }

        public static async Task<TestDb> CreateAsync(bool applySchema = true)
        {
            var serverConn = GetConfiguredConnectionString()
                ?? throw new InvalidOperationException(
                    $"Set environment variable '{ConnectionStringEnvVar}' to a local MariaDB connection string to run DB integration tests.");

            var dbName = "fax_test_" + Guid.NewGuid().ToString("N");
            using (var conn = new MySqlConnection(serverConn))
            {
                await conn.OpenAsync();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"CREATE DATABASE `{dbName}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
                await cmd.ExecuteNonQueryAsync();
            }

            var testDb = new TestDb(serverConn, dbName);
            if (applySchema)
                await Migrator.ApplyAsync(testDb.Db, testDb.ScriptFolder);

            return testDb;
        }

        public async Task EnsureAdminUserAsync(string? password = null)
        {
            var effectivePassword = password ?? ("A@" + Guid.NewGuid().ToString("N"));
            using var conn = await Db.OpenAsync();
            var escaped = MySqlHelper.EscapeString(effectivePassword);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = password == null
                ? $"CREATE USER IF NOT EXISTS 'admin'@'%' IDENTIFIED BY '{escaped}';"
                : $"CREATE USER IF NOT EXISTS 'admin'@'%' IDENTIFIED BY '{escaped}'; ALTER USER 'admin'@'%' IDENTIFIED BY '{escaped}';";
            await cmd.ExecuteNonQueryAsync();
        }

        public CoreDb CreateUserDb(string username, string password)
        {
            var builder = new MySqlConnectionStringBuilder(_adminServerConnectionString)
            {
                Database = _dbName,
                UserID = username,
                Password = password
            };
            return new CoreDb(builder.ConnectionString);
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                using var conn = new MySqlConnection(_adminServerConnectionString);
                await conn.OpenAsync();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"DROP DATABASE IF EXISTS `{_dbName}`;";
                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // Best-effort cleanup of throwaway database.
            }
        }

        private static string BuildDatabaseConnectionString(string serverConn, string dbName)
        {
            var builder = new MySqlConnectionStringBuilder(serverConn)
            {
                Database = dbName
            };
            return builder.ConnectionString;
        }
    }
}
