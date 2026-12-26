using System;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class AuditTests
    {
        [Fact]
        public async Task Write_InRolledBackTransaction_LeavesNoEntry()
        {
            await using var testDb = await TestDb.CreateAsync();
            var audit = new AuditRepository(testDb.Db);

            using (var conn = await testDb.Db.OpenAsync())
            using (var tx = await conn.BeginTransactionAsync())
            {
                await audit.WriteAsync(tx, AuditAction.FaxAdd, "fax", 1, new { subject = "test" });
                await tx.RollbackAsync();
            }

            var page = await audit.SearchAsync(null, null, null, null, null, 1);
            Assert.Equal(0, page.TotalCount);
            Assert.Empty(page.Items);
        }

        [Fact]
        public async Task Search_ByActionAndDate_ReturnsNewestFirst()
        {
            await using var testDb = await TestDb.CreateAsync();
            var audit = new AuditRepository(testDb.Db);

            using (var conn = await testDb.Db.OpenAsync())
            using (var tx = await conn.BeginTransactionAsync())
            {
                await audit.WriteAsync(tx, AuditAction.FaxAdd, "fax", 1, new { seq = 1 });
                await audit.WriteAsync(tx, AuditAction.Login, "session", null, new { seq = 2 });
                await audit.WriteAsync(tx, AuditAction.FaxAdd, "fax", 2, new { seq = 3 });
                await tx.CommitAsync();
            }

            var today = DateTime.Today;
            var page = await audit.SearchAsync(today.AddDays(-1), today.AddDays(1), null, AuditAction.FaxAdd, null, 1);

            Assert.Equal(2, page.TotalCount);
            Assert.Equal(2, page.Items[0].EntityId);
            Assert.Equal(1, page.Items[1].EntityId);
        }

        [Fact]
        public async Task Search_Page2_SkipsFirst50()
        {
            await using var testDb = await TestDb.CreateAsync();
            var audit = new AuditRepository(testDb.Db);

            using (var conn = await testDb.Db.OpenAsync())
            using (var tx = await conn.BeginTransactionAsync())
            {
                for (var i = 1; i <= 55; i++)
                {
                    await audit.WriteAsync(tx, AuditAction.FaxAdd, "fax", i, new { seq = i });
                }
                await tx.CommitAsync();
            }

            var page1 = await audit.SearchAsync(null, null, null, null, null, 1);
            var page2 = await audit.SearchAsync(null, null, null, null, null, 2);

            Assert.Equal(55, page1.TotalCount);
            Assert.Equal(50, page1.Items.Count);
            Assert.Equal(55, page2.TotalCount);
            Assert.Equal(5, page2.Items.Count);
            Assert.Equal(5, page2.Items[0].EntityId);
            Assert.Equal(1, page2.Items[4].EntityId);
        }
    }
}
