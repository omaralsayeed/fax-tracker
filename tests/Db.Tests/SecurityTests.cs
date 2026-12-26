using System;
using System.IO;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using MySqlConnector;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class SecurityTests
    {
        [Fact]
        public async Task CreateAccount_RejectsUsername()
        {
            await using var testDb = await TestDb.CreateAsync();
            var accounts = new AccountRepository(testDb.Db);

            await Assert.ThrowsAsync<ArgumentException>(
                () => accounts.CreateBranchAccountAsync("a'; DROP", "TestPass!123"));
        }

        [Fact]
        public async Task BranchUser_CannotSelectFaxes()
        {
            await using var testDb = await TestDb.CreateAsync();
            await testDb.EnsureAdminUserAsync();
            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "002_security.sql"));
            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "003_branch_procs.sql"));

            var username = "br_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var password = "P@" + Guid.NewGuid().ToString("N");
            var accounts = new AccountRepository(testDb.Db);
            await accounts.CreateBranchAccountAsync(username, password);
            try
            {
                var branchDb = testDb.CreateUserDb(username, password);
                using var conn = await branchDb.OpenAsync();
                var ex = await Assert.ThrowsAsync<MySqlException>(() => conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM faxes;"));
                Assert.Equal(1142, ex.Number);
            }
            finally
            {
                await accounts.DropAccountAsync(username);
            }
        }

        [Fact]
        public async Task Admin_CannotUpdateOrDeleteAuditLog()
        {
            await using var testDb = await TestDb.CreateAsync();
            var adminPassword = "A@" + Guid.NewGuid().ToString("N");
            await testDb.EnsureAdminUserAsync(adminPassword);

            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "002_security.sql"));

            var adminDb = testDb.CreateUserDb("admin", adminPassword);
            using (var conn = await adminDb.OpenAsync())
            {
                var updateEx = await Assert.ThrowsAsync<MySqlException>(
                    () => conn.ExecuteAsync("UPDATE audit_log SET action = 'Login';"));
                Assert.Equal(1142, updateEx.Number);

                var deleteEx = await Assert.ThrowsAsync<MySqlException>(
                    () => conn.ExecuteAsync("DELETE FROM audit_log;"));
                Assert.Equal(1142, deleteEx.Number);
            }
        }

        [Fact]
        public async Task LockedUser_CannotConnect()
        {
            await using var testDb = await TestDb.CreateAsync();
            await testDb.EnsureAdminUserAsync();
            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "002_security.sql"));
            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "003_branch_procs.sql"));

            var username = "br_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var password = "P@" + Guid.NewGuid().ToString("N");
            var accounts = new AccountRepository(testDb.Db);
            await accounts.CreateBranchAccountAsync(username, password);
            try
            {
                await accounts.SetLockedAsync(username, locked: true);
                var branchDb = testDb.CreateUserDb(username, password);
                await Assert.ThrowsAsync<MySqlException>(() => branchDb.OpenAsync());
            }
            finally
            {
                await accounts.DropAccountAsync(username);
            }
        }
    }
}
