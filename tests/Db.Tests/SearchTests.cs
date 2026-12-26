using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class SearchTests
    {
        [Fact]
        public async Task TwoSources_OneBranch_CombinesCorrectly()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (s1, s2, b1, b2, _) = await SeedAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            var f1 = await faxes.CreateAsync(new FaxInput("أول", s1, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            await faxes.CreateAsync(new FaxInput("ثاني", s1, null, null, new[] { new RecipientInput(b2, null, null) }, null));
            var f3 = await faxes.CreateAsync(new FaxInput("ثالث", s2, null, null, new[] { new RecipientInput(b1, null, null) }, null));

            var page = await faxes.SearchAsync(
                FaxScope.Active,
                new FaxFilter(null, null, null, new[] { b1 }, new[] { s1, s2 }, null, null, null),
                presentationsOnly: false,
                page: 1);

            Assert.Equal(2, page.TotalCount);
            Assert.Contains(page.Items, r => r.Id == f1);
            Assert.Contains(page.Items, r => r.Id == f3);
        }

        [Fact]
        public async Task ToDate_IncludesFaxAt2359()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (s1, _, b1, _, _) = await SeedAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            var faxId = await faxes.CreateAsync(new FaxInput("نهاية اليوم", s1, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            var day = new DateTime(2026, 6, 15);
            using (var conn = await testDb.Db.OpenAsync())
            {
                await conn.ExecuteAsync(
                    "UPDATE faxes SET created_at = '2026-06-15 23:59:59' WHERE id = @faxId;",
                    new { faxId });
            }

            var page = await faxes.SearchAsync(
                FaxScope.Active,
                new FaxFilter(null, day, day, null, null, null, null, null),
                presentationsOnly: false,
                page: 1);

            Assert.Equal(1, page.TotalCount);
            Assert.Equal(faxId, page.Items[0].Id);
        }

        [Fact]
        public async Task ArabicSubjectSearch_Matches()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (s1, _, b1, _, _) = await SeedAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            await faxes.CreateAsync(new FaxInput("تقرير المتابعة الشهري", s1, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            await faxes.CreateAsync(new FaxInput("مكاتبة إدارية", s1, null, null, new[] { new RecipientInput(b1, null, null) }, null));

            var page = await faxes.SearchAsync(
                FaxScope.Active,
                new FaxFilter("المتابعة", null, null, null, null, null, null, null),
                presentationsOnly: false,
                page: 1);

            Assert.Equal(1, page.TotalCount);
        }

        [Fact]
        public async Task PercentSign_IsLiteral()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (s1, _, b1, _, _) = await SeedAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            await faxes.CreateAsync(new FaxInput("نسبة الإنجاز 100%", s1, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            await faxes.CreateAsync(new FaxInput("نسبة الإنجاز الكامل", s1, null, null, new[] { new RecipientInput(b1, null, null) }, null));

            var page = await faxes.SearchAsync(
                FaxScope.Active,
                new FaxFilter("%", null, null, null, null, null, null, null),
                presentationsOnly: false,
                page: 1);

            Assert.Equal(1, page.TotalCount);
            Assert.Contains("%", page.Items[0].Subject);
        }

        [Fact]
        public async Task Page_Returns50AndTotal()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (s1, _, b1, _, _) = await SeedAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            for (var i = 1; i <= 55; i++)
            {
                await faxes.CreateAsync(new FaxInput($"فاكس {i}", s1, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            }

            var page1 = await faxes.SearchAsync(FaxScope.Active, null, presentationsOnly: false, page: 1);
            var page2 = await faxes.SearchAsync(FaxScope.Active, null, presentationsOnly: false, page: 2);

            Assert.Equal(55, page1.TotalCount);
            Assert.Equal(50, page1.Items.Count);
            Assert.Equal(55, page2.TotalCount);
            Assert.Equal(5, page2.Items.Count);
        }

        [Fact]
        public async Task Delivered_True_RequiresAllBranches()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (s1, _, b1, b2, soldier1) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));
            var delivery = new DeliveryRepository(testDb.Db, audit);

            var partialId = await faxes.CreateAsync(new FaxInput(
                "جزئي", s1, null, null, new[] { new RecipientInput(b1, null, null), new RecipientInput(b2, null, null) }, null));
            await delivery.DeliverAsync(partialId, b1, soldier1, null);

            var deliveredOnly = await faxes.SearchAsync(
                FaxScope.Active,
                new FaxFilter(null, null, null, null, null, Delivered: true, null, null),
                presentationsOnly: false,
                page: 1);

            var pendingOnly = await faxes.SearchAsync(
                FaxScope.Active,
                new FaxFilter(null, null, null, null, null, Delivered: false, null, null),
                presentationsOnly: false,
                page: 1);

            Assert.Equal(0, deliveredOnly.TotalCount);
            Assert.Equal(1, pendingOnly.TotalCount);
            Assert.Equal(partialId, pendingOnly.Items[0].Id);
        }

        [Fact]
        [Trait("Category", "Performance")]
        public async Task Search_30000Faxes_Under1s()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (s1, _, b1, _, _) = await SeedAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            using (var conn = await testDb.Db.OpenAsync())
            {
                for (var batch = 0; batch < 30; batch++)
                {
                    var values = string.Join(",", Enumerable.Range(1, 1000).Select(i =>
                    {
                        var seq = batch * 1000 + i;
                        return $"('2026-01-01-{seq}', 'موضوع فاكس رقم {seq}', {s1}, 'جهة 1', 0, NOW())";
                    }));
                    await conn.ExecuteAsync(
                        $"INSERT INTO faxes (registry_no, subject, source_id, source_name, has_presentation, created_at) VALUES {values};");
                }

                await conn.ExecuteAsync(
                    "INSERT INTO fax_recipients (fax_id, branch_id) SELECT id, @b1 FROM faxes;",
                    new { b1 });
            }

            var sw = Stopwatch.StartNew();
            var page = await faxes.SearchAsync(
                FaxScope.Active,
                new FaxFilter("29500", null, null, new[] { b1 }, new[] { s1 }, null, null, null),
                presentationsOnly: false,
                page: 1);
            sw.Stop();

            Assert.True(page.TotalCount >= 1);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), $"Search took {sw.Elapsed.TotalMilliseconds:F0} ms (target < 1000 ms).");
        }

        private static FaxRepository CreateFaxRepo(TestDb testDb)
        {
            var audit = new AuditRepository(testDb.Db);
            return new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));
        }

        private static async Task<(int S1, int S2, int B1, int B2, int Soldier1)> SeedAsync(TestDb testDb)
        {
            using var conn = await testDb.Db.OpenAsync();
            var s1 = await conn.ExecuteScalarAsync<int>("INSERT INTO sources (name) VALUES ('جهة 1'); SELECT LAST_INSERT_ID();");
            var s2 = await conn.ExecuteScalarAsync<int>("INSERT INTO sources (name) VALUES ('جهة 2'); SELECT LAST_INSERT_ID();");
            var b1 = await conn.ExecuteScalarAsync<int>("INSERT INTO branches (name, db_username, is_active) VALUES ('فرع 1', 'br_one', 1); SELECT LAST_INSERT_ID();");
            var b2 = await conn.ExecuteScalarAsync<int>("INSERT INTO branches (name, db_username, is_active) VALUES ('فرع 2', 'br_two', 1); SELECT LAST_INSERT_ID();");
            var soldier1 = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO soldiers (branch_id, name, mobile, discharge_date, is_discharged) VALUES (@b1, 'مجند 1', '0101', CURDATE() + INTERVAL 30 DAY, 0); SELECT LAST_INSERT_ID();",
                new { b1 });
            return (s1, s2, b1, b2, soldier1);
        }
    }
}
