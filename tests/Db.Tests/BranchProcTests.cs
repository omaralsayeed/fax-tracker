using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using MySqlConnector;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class BranchProcTests
    {
        [Fact]
        public async Task Get_Twice_KeepsFirstSeen_UpdatesLastSeen()
        {
            await using var ctx = await SetupAsync();
            var faxId = await ctx.Faxes.CreateAsync(new FaxInput(
                "فاكس فرع 1", ctx.SourceId, null, null, new[] { new RecipientInput(ctx.B1, null, null) }, null));

            var first = await ctx.Gateway1.GetFaxAsync(faxId);
            Assert.NotNull(first);
            var firstSeen = first!.Recipients.Single(r => r.BranchId == ctx.B1).FirstSeenAt;
            Assert.NotNull(firstSeen);

            await Task.Delay(1100);
            var second = await ctx.Gateway1.GetFaxAsync(faxId);
            var rec2 = second!.Recipients.Single(r => r.BranchId == ctx.B1);

            Assert.Equal(firstSeen, rec2.FirstSeenAt);
            Assert.True(rec2.LastSeenAt >= rec2.FirstSeenAt);

            var views = await ctx.Audit.SearchAsync(null, null, ctx.User1, AuditAction.FirstView, null, 1);
            Assert.Equal(1, views.TotalCount);
        }

        [Fact]
        public async Task Get_OtherBranchFax_Allowed_AndLogged()
        {
            await using var ctx = await SetupAsync();
            var faxId = await ctx.Faxes.CreateAsync(new FaxInput(
                "فاكس فرع 2", ctx.SourceId, null, null, new[] { new RecipientInput(ctx.B2, null, null) }, null));

            var details = await ctx.Gateway1.GetFaxAsync(faxId);
            Assert.NotNull(details);

            var views = await ctx.Audit.SearchAsync(null, null, ctx.User1, AuditAction.FirstView, null, 1);
            Assert.Equal(1, views.TotalCount);
            Assert.Equal(faxId, views.Items[0].EntityId);
        }

        [Fact]
        public async Task Deliver_FaxNotAddressedToCaller_Fails()
        {
            await using var ctx = await SetupAsync();
            var faxId = await ctx.Faxes.CreateAsync(new FaxInput(
                "فاكس فرع 2", ctx.SourceId, null, null, new[] { new RecipientInput(ctx.B2, null, null) }, null));

            await Assert.ThrowsAsync<MySqlException>(() => ctx.Gateway1.DeliverAsync(faxId, ctx.Soldier1, null));
        }

        [Fact]
        public async Task Get_TrashedFax_ReturnsNothing_AndArchivedWorks()
        {
            await using var ctx = await SetupAsync();
            var trashedId = await ctx.Faxes.CreateAsync(new FaxInput(
                "محذوف", ctx.SourceId, null, null, new[] { new RecipientInput(ctx.B1, null, null) }, null));
            var archivedId = await ctx.Faxes.CreateAsync(new FaxInput(
                "مؤرشف", ctx.SourceId, null, null, new[] { new RecipientInput(ctx.B1, null, null) }, null));

            await ctx.Faxes.TrashAsync(new[] { trashedId });
            await ctx.Faxes.SetArchivedAsync(new[] { archivedId }, archived: true);

            Assert.Null(await ctx.Gateway1.GetFaxAsync(trashedId));
            Assert.NotNull(await ctx.Gateway1.GetFaxAsync(archivedId));
        }

        [Fact]
        public async Task DeactivatedBranch_OpenConnection_IsRejected()
        {
            await using var ctx = await SetupAsync();
            using (var conn = await ctx.TestDb.Db.OpenAsync())
            {
                await conn.ExecuteAsync("UPDATE branches SET is_active = 0 WHERE id = @id;", new { id = ctx.B1 });
            }

            await Assert.ThrowsAsync<MySqlException>(() => ctx.Gateway1.ServerNowAsync());
        }

        private static async Task<BranchTestContext> SetupAsync()
        {
            var testDb = await TestDb.CreateAsync();
            await testDb.EnsureAdminUserAsync();
            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "002_security.sql"));
            await Migrator.ExecuteScriptFileAsync(testDb.Db, Path.Combine(testDb.ScriptFolder, "003_branch_procs.sql"));

            var accounts = new AccountRepository(testDb.Db);
            var audit = new AuditRepository(testDb.Db);
            var branches = new BranchRepository(testDb.Db, accounts, audit);
            var soldiers = new SoldierRepository(testDb.Db, audit);
            var sources = new SourceRepository(testDb.Db, audit);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));

            var u1 = "b1_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var p1 = "P@" + Guid.NewGuid().ToString("N");
            var u2 = "b2_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var p2 = "P@" + Guid.NewGuid().ToString("N");

            var b1 = await branches.AddAsync("فرع 1", u1, p1);
            var b2 = await branches.AddAsync("فرع 2", u2, p2);
            var sourceId = await sources.AddAsync("جهة اختبار");
            var soldier1 = await soldiers.AddAsync(new Soldier(0, b1, "مجند 1", "0101", DateTime.Today.AddDays(30), false));

            var gateway1 = new BranchGateway(testDb.CreateUserDb(u1, p1));
            return new BranchTestContext(testDb, accounts, audit, faxes, sourceId, b1, b2, soldier1, u1, u2, gateway1);
        }

        private sealed class BranchTestContext : IAsyncDisposable
        {
            public BranchTestContext(
                TestDb testDb,
                AccountRepository accounts,
                AuditRepository audit,
                FaxRepository faxes,
                int sourceId,
                int b1,
                int b2,
                int soldier1,
                string user1,
                string user2,
                BranchGateway gateway1)
            {
                TestDb = testDb;
                Accounts = accounts;
                Audit = audit;
                Faxes = faxes;
                SourceId = sourceId;
                B1 = b1;
                B2 = b2;
                Soldier1 = soldier1;
                User1 = user1;
                User2 = user2;
                Gateway1 = gateway1;
            }

            public TestDb TestDb { get; }
            public AccountRepository Accounts { get; }
            public AuditRepository Audit { get; }
            public FaxRepository Faxes { get; }
            public int SourceId { get; }
            public int B1 { get; }
            public int B2 { get; }
            public int Soldier1 { get; }
            public string User1 { get; }
            public string User2 { get; }
            public BranchGateway Gateway1 { get; }

            public async ValueTask DisposeAsync()
            {
                try { await Accounts.DropAccountAsync(User1); } catch { }
                try { await Accounts.DropAccountAsync(User2); } catch { }
                await TestDb.DisposeAsync();
            }
        }
    }
}
