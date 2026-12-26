using System;
using System.IO;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using MySqlConnector;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class ReferenceDataTests
    {
        [Fact]
        public async Task DeleteBranch_WithFaxes_Throws()
        {
            await using var testDb = await TestDb.CreateAsync();
            await testDb.EnsureAdminUserAsync();
            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "002_security.sql"));

            var accounts = new AccountRepository(testDb.Db);
            var audit = new AuditRepository(testDb.Db);
            var branches = new BranchRepository(testDb.Db, accounts, audit);

            var username = "br_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var branchId = await branches.AddAsync("فرع الاختبار", username, "P@" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var conn = await testDb.Db.OpenAsync())
                {
                    var faxId = await conn.ExecuteScalarAsync<int>(
                        @"INSERT INTO faxes (registry_no, subject, source_id, source_name)
                          VALUES ('2026-12-26-1', 'فاكس تجريبي', NULL, 'جهة');
                          SELECT LAST_INSERT_ID();");
                    await conn.ExecuteAsync(
                        "INSERT INTO fax_recipients (fax_id, branch_id) VALUES (@faxId, @branchId);",
                        new { faxId, branchId });
                }

                await Assert.ThrowsAsync<InvalidOperationException>(() => branches.DeleteAsync(branchId));
            }
            finally
            {
                using (var conn = await testDb.Db.OpenAsync())
                {
                    await conn.ExecuteAsync("DELETE FROM fax_recipients WHERE branch_id = @branchId;", new { branchId });
                }
                await branches.DeleteAsync(branchId);
            }
        }

        [Fact]
        public async Task Deactivate_LocksAccount()
        {
            await using var testDb = await TestDb.CreateAsync();
            await testDb.EnsureAdminUserAsync();
            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "002_security.sql"));

            var accounts = new AccountRepository(testDb.Db);
            var audit = new AuditRepository(testDb.Db);
            var branches = new BranchRepository(testDb.Db, accounts, audit);

            var username = "br_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var password = "P@" + Guid.NewGuid().ToString("N");
            var branchId = await branches.AddAsync("فرع معطل", username, password);
            try
            {
                await branches.SetActiveAsync(branchId, false);
                var branchDb = testDb.CreateUserDb(username, password);
                await Assert.ThrowsAsync<MySqlException>(() => branchDb.OpenAsync());

                var active = await branches.ListAsync(includeInactive: false);
                Assert.DoesNotContain(active, b => b.Id == branchId);
            }
            finally
            {
                await branches.DeleteAsync(branchId);
            }
        }

        [Fact]
        public async Task Discharge_DueToday()
        {
            await using var testDb = await TestDb.CreateAsync();
            var audit = new AuditRepository(testDb.Db);
            var soldiers = new SoldierRepository(testDb.Db, audit);

            int branchId;
            using (var conn = await testDb.Db.OpenAsync())
            {
                branchId = await conn.ExecuteScalarAsync<int>(
                    @"INSERT INTO branches (name, db_username, is_active)
                      VALUES ('فرع', 'branch_tmp', 1);
                      SELECT LAST_INSERT_ID();");
            }

            var dueId = await soldiers.AddAsync(new Soldier(0, branchId, "مجند منتهي", "01000000001", DateTime.Today, false));
            var futureId = await soldiers.AddAsync(new Soldier(0, branchId, "مجند مستمر", "01000000002", DateTime.Today.AddDays(1), false));

            var count = await soldiers.DischargeDueAsync();
            Assert.Equal(1, count);

            var active = await soldiers.ListActiveAsync(branchId);
            Assert.Single(active);
            Assert.Equal(futureId, active[0].Id);

            using (var conn = await testDb.Db.OpenAsync())
            {
                var discharged = await conn.QuerySingleAsync<(bool IsDischarged, string? Mobile)>(
                    "SELECT is_discharged AS IsDischarged, mobile AS Mobile FROM soldiers WHERE id = @dueId;",
                    new { dueId });
                Assert.True(discharged.IsDischarged);
                Assert.Null(discharged.Mobile);
            }

            var dischargeAudits = await audit.SearchAsync(null, null, "system", AuditAction.Discharge, null, 1);
            Assert.Equal(1, dischargeAudits.TotalCount);
            Assert.Equal(dueId, dischargeAudits.Items[0].EntityId);
        }

        [Fact]
        public async Task DeleteSource_UsedByFax()
        {
            await using var testDb = await TestDb.CreateAsync();
            var audit = new AuditRepository(testDb.Db);
            var sources = new SourceRepository(testDb.Db, audit);

            var sourceId = await sources.AddAsync("الأمانة العامة");
            int faxId;
            using (var conn = await testDb.Db.OpenAsync())
            {
                faxId = await conn.ExecuteScalarAsync<int>(
                    @"INSERT INTO faxes (registry_no, subject, source_id, source_name)
                      VALUES ('2026-12-26-2', 'موضوع', @sourceId, 'الأمانة العامة');
                      SELECT LAST_INSERT_ID();",
                    new { sourceId });
            }

            await sources.DeleteAsync(sourceId);

            using (var conn = await testDb.Db.OpenAsync())
            {
                var fax = await conn.QuerySingleAsync<(int? SourceId, string SourceName)>(
                    "SELECT source_id AS SourceId, source_name AS SourceName FROM faxes WHERE id = @faxId;",
                    new { faxId });
                Assert.Null(fax.SourceId);
                Assert.Equal("الأمانة العامة", fax.SourceName);
            }
        }

        [Fact]
        public async Task RenameSource_UpdatesLinkedFaxNames()
        {
            await using var testDb = await TestDb.CreateAsync();
            var audit = new AuditRepository(testDb.Db);
            var sources = new SourceRepository(testDb.Db, audit);

            var sourceId = await sources.AddAsync("اسم قديم");
            int faxId;
            using (var conn = await testDb.Db.OpenAsync())
            {
                faxId = await conn.ExecuteScalarAsync<int>(
                    @"INSERT INTO faxes (registry_no, subject, source_id, source_name)
                      VALUES ('2026-12-26-3', 'موضوع', @sourceId, 'اسم قديم');
                      SELECT LAST_INSERT_ID();",
                    new { sourceId });
            }

            await sources.RenameAsync(sourceId, "اسم جديد");

            using (var conn = await testDb.Db.OpenAsync())
            {
                var sourceName = await conn.ExecuteScalarAsync<string>(
                    "SELECT source_name FROM faxes WHERE id = @faxId;",
                    new { faxId });
                Assert.Equal("اسم جديد", sourceName);
            }
        }
    }
}
