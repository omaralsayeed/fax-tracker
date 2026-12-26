using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class DeliveryTests
    {
        [Fact]
        public async Task Deliver_OtherBranchSoldier_Throws()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, b2, _, _, s2) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));
            var delivery = new DeliveryRepository(testDb.Db, audit);

            var faxId = await faxes.CreateAsync(new FaxInput(
                "فاكس", sourceId, null, null, new[] { new RecipientInput(b1, null, null), new RecipientInput(b2, null, null) }, null));

            await Assert.ThrowsAsync<InvalidOperationException>(() => delivery.DeliverAsync(faxId, b1, s2, null));
        }

        [Fact]
        public async Task Deliver_DischargedSoldier_Throws()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, _, _, s1, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));
            var delivery = new DeliveryRepository(testDb.Db, audit);

            using (var conn = await testDb.Db.OpenAsync())
            {
                await conn.ExecuteAsync("UPDATE soldiers SET is_discharged = 1, mobile = NULL WHERE id = @s1;", new { s1 });
            }

            var faxId = await faxes.CreateAsync(new FaxInput(
                "فاكس", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));

            await Assert.ThrowsAsync<InvalidOperationException>(() => delivery.DeliverAsync(faxId, b1, s1, null));
        }

        [Fact]
        public async Task Deliver_OneOfThree_OthersStayPending()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, b2, b3, s1, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));
            var delivery = new DeliveryRepository(testDb.Db, audit);

            var faxId = await faxes.CreateAsync(new FaxInput(
                "فاكس ثلاثي", sourceId, null, null,
                new[] { new RecipientInput(b1, null, null), new RecipientInput(b2, null, null), new RecipientInput(b3, null, null) },
                null));

            await delivery.DeliverAsync(faxId, b1, s1, null);

            var details = await faxes.GetAsync(faxId);
            Assert.NotNull(details!.Recipients.Single(r => r.BranchId == b1).ReceivedAt);
            Assert.Null(details.Recipients.Single(r => r.BranchId == b2).ReceivedAt);
            Assert.Null(details.Recipients.Single(r => r.BranchId == b3).ReceivedAt);
        }

        [Fact]
        public async Task Bulk_SkipsFaxWithoutBranch_AndAlreadyDelivered()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, b2, _, s1, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));
            var delivery = new DeliveryRepository(testDb.Db, audit);

            var faxDelivered = await faxes.CreateAsync(new FaxInput(
                "مسلم", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            await delivery.DeliverAsync(faxDelivered, b1, s1, null);

            var faxOther = await faxes.CreateAsync(new FaxInput(
                "لفرع آخر", sourceId, null, null, new[] { new RecipientInput(b2, null, null) }, null));

            var faxPending = await faxes.CreateAsync(new FaxInput(
                "معلق", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));

            var result = await delivery.DeliverManyAsync(new[] { faxDelivered, faxOther, faxPending }, b1, s1, null);

            Assert.Equal(1, result.Delivered);
            Assert.Equal(2, result.Skipped.Count);
        }

        [Fact]
        public async Task ReceiverName_SurvivesDischarge()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, _, _, s1, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));
            var delivery = new DeliveryRepository(testDb.Db, audit);
            var soldiers = new SoldierRepository(testDb.Db, audit);

            var faxId = await faxes.CreateAsync(new FaxInput(
                "فاكس", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            await delivery.DeliverAsync(faxId, b1, s1, null);

            using (var conn = await testDb.Db.OpenAsync())
            {
                await conn.ExecuteAsync("UPDATE soldiers SET discharge_date = CURDATE() WHERE id = @s1;", new { s1 });
            }

            await soldiers.DischargeDueAsync();

            var details = await faxes.GetAsync(faxId);
            Assert.Equal("مجند أول", details!.Recipients.Single(r => r.BranchId == b1).ReceiverName);
        }

        private static async Task<(int SourceId, int B1, int B2, int B3, int S1, int S2)> SeedAsync(TestDb testDb)
        {
            using var conn = await testDb.Db.OpenAsync();
            var sourceId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO sources (name) VALUES ('جهة'); SELECT LAST_INSERT_ID();");
            var b1 = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO branches (name, db_username, is_active) VALUES ('فرع 1', 'br_one', 1); SELECT LAST_INSERT_ID();");
            var b2 = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO branches (name, db_username, is_active) VALUES ('فرع 2', 'br_two', 1); SELECT LAST_INSERT_ID();");
            var b3 = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO branches (name, db_username, is_active) VALUES ('فرع 3', 'br_three', 1); SELECT LAST_INSERT_ID();");
            var s1 = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO soldiers (branch_id, name, mobile, discharge_date, is_discharged) VALUES (@b1, 'مجند أول', '0101', CURDATE() + INTERVAL 30 DAY, 0); SELECT LAST_INSERT_ID();",
                new { b1 });
            var s2 = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO soldiers (branch_id, name, mobile, discharge_date, is_discharged) VALUES (@b2, 'مجند ثاني', '0102', CURDATE() + INTERVAL 30 DAY, 0); SELECT LAST_INSERT_ID();",
                new { b2 });
            return (sourceId, b1, b2, b3, s1, s2);
        }
    }
}
