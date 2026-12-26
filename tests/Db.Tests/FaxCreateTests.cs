using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class FaxCreateTests
    {
        [Fact]
        public async Task FirstFaxOfDay_Is_yyyy_MM_dd_1()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, branchId) = await SeedSourceAndBranchAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            var id = await faxes.CreateAsync(new FaxInput(
                "فاكس أول", sourceId, null, null, new[] { new RecipientInput(branchId, null, null) }, null));

            var details = await faxes.GetAsync(id);
            Assert.NotNull(details);

            using var conn = await testDb.Db.OpenAsync();
            var serverDate = await conn.ExecuteScalarAsync<DateTime>("SELECT CURDATE();");
            Assert.Equal($"{serverDate:yyyy-MM-dd}-1", details!.RegistryNo);
        }

        [Fact]
        public async Task TwentyParallelCreates_GiveUniqueNumbers1To20()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, branchId) = await SeedSourceAndBranchAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            var tasks = Enumerable.Range(1, 20).Select(i => faxes.CreateAsync(new FaxInput(
                $"فاكس {i}", sourceId, null, null, new[] { new RecipientInput(branchId, null, null) }, null)));

            var ids = await Task.WhenAll(tasks);

            using var conn = await testDb.Db.OpenAsync();
            var serverDate = await conn.ExecuteScalarAsync<DateTime>("SELECT CURDATE();");
            var prefix = $"{serverDate:yyyy-MM-dd}-";

            var numbers = (await conn.QueryAsync<string>(
                "SELECT registry_no FROM faxes WHERE id IN @ids;", new { ids })).ToList();

            var expected = Enumerable.Range(1, 20).Select(n => prefix + n).OrderBy(x => x).ToList();
            Assert.Equal(expected, numbers.OrderBy(x => x).ToList());
        }

        [Fact]
        public async Task NewDay_RestartsAt1()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, branchId) = await SeedSourceAndBranchAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            using (var conn = await testDb.Db.OpenAsync())
            {
                await conn.ExecuteAsync(
                    "INSERT INTO daily_counters (day, last_no) VALUES (CURDATE() - INTERVAL 1 DAY, 99);");
            }

            var id = await faxes.CreateAsync(new FaxInput(
                "يوم جديد", sourceId, null, null, new[] { new RecipientInput(branchId, null, null) }, null));

            var details = await faxes.GetAsync(id);
            Assert.NotNull(details);

            using (var conn = await testDb.Db.OpenAsync())
            {
                var serverDate = await conn.ExecuteScalarAsync<DateTime>("SELECT CURDATE();");
                Assert.Equal($"{serverDate:yyyy-MM-dd}-1", details!.RegistryNo);
            }
        }

        [Fact]
        public async Task Create_SavesBothEndorsements()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, branchId) = await SeedSourceAndBranchAsync(testDb);
            var faxes = CreateFaxRepo(testDb);

            var id = await faxes.CreateAsync(new FaxInput(
                "موضوع بتأشيرتين",
                sourceId,
                "موافقة رئيس الشعبة",
                "للعرض نائب رئيس الشعبة",
                new[] { new RecipientInput(branchId, null, null) },
                null));

            var details = await faxes.GetAsync(id);
            Assert.NotNull(details);
            Assert.Equal("موافقة رئيس الشعبة", details!.HeadEndorsement);
            Assert.Equal("للعرض نائب رئيس الشعبة", details.DeputyEndorsement);
        }

        private static FaxRepository CreateFaxRepo(TestDb testDb)
        {
            var audit = new AuditRepository(testDb.Db);
            var attachments = new AttachmentRepository(testDb.Db, audit);
            return new FaxRepository(testDb.Db, audit, attachments);
        }

        private static async Task<(int SourceId, int BranchId)> SeedSourceAndBranchAsync(TestDb testDb)
        {
            using var conn = await testDb.Db.OpenAsync();
            var sourceId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO sources (name) VALUES ('الأمانة'); SELECT LAST_INSERT_ID();");
            var branchId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO branches (name, db_username, is_active) VALUES ('الفرع الأول', 'br_one', 1); SELECT LAST_INSERT_ID();");
            return (sourceId, branchId);
        }
    }
}
