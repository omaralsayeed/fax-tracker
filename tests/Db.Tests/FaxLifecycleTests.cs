using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class FaxLifecycleTests
    {
        [Fact]
        public async Task Update_KeptBranch_RetainsRecipientIdDeliveryAndViews()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, b2, soldierId) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var attachments = new AttachmentRepository(testDb.Db, audit);
            var faxes = new FaxRepository(testDb.Db, audit, attachments);
            var delivery = new DeliveryRepository(testDb.Db, audit);

            var faxId = await faxes.CreateAsync(new FaxInput(
                "أصل", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            await delivery.DeliverAsync(faxId, b1, soldierId, null);

            using (var conn = await testDb.Db.OpenAsync())
            {
                await conn.ExecuteAsync(
                    "INSERT INTO fax_views (fax_id, branch_id, first_seen_at, last_seen_at) VALUES (@faxId, @b1, NOW(), NOW());",
                    new { faxId, b1 });
            }

            var before = await faxes.GetAsync(faxId);
            var keptBefore = before!.Recipients.Single(r => r.BranchId == b1);

            await faxes.UpdateAsync(faxId, new FaxInput(
                "معدل", sourceId, null, null,
                new[] { new RecipientInput(b1, null, null), new RecipientInput(b2, null, null) }, null));

            var after = await faxes.GetAsync(faxId);
            var keptAfter = after!.Recipients.Single(r => r.BranchId == b1);

            Assert.Equal(keptBefore.Id, keptAfter.Id);
            Assert.Equal(keptBefore.ReceivedAt, keptAfter.ReceivedAt);
            Assert.Equal(keptBefore.ReceiverName, keptAfter.ReceiverName);
            Assert.Equal(keptBefore.FirstSeenAt, keptAfter.FirstSeenAt);
        }

        [Fact]
        public async Task Update_AddedBranch_GetsNewRecipientId()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, b2, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));

            var faxId = await faxes.CreateAsync(new FaxInput(
                "أصل", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            var beforeId = (await faxes.GetAsync(faxId))!.Recipients.Single().Id;

            await faxes.UpdateAsync(faxId, new FaxInput(
                "أصل", sourceId, null, null,
                new[] { new RecipientInput(b1, null, null), new RecipientInput(b2, null, null) }, null));

            var after = await faxes.GetAsync(faxId);
            var added = after!.Recipients.Single(r => r.BranchId == b2);
            Assert.True(added.Id > beforeId);
        }

        [Fact]
        public async Task Update_DoesNotChangeRegistryNo()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, _, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));

            var faxId = await faxes.CreateAsync(new FaxInput(
                "قبل", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            var originalRegNo = (await faxes.GetAsync(faxId))!.RegistryNo;

            await faxes.UpdateAsync(faxId, new FaxInput(
                "بعد", sourceId, "تأشيرة", null, new[] { new RecipientInput(b1, null, null) }, null));

            Assert.Equal(originalRegNo, (await faxes.GetAsync(faxId))!.RegistryNo);
        }

        [Fact]
        public async Task Update_WritesOldAndNewToAudit()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, _, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));

            var faxId = await faxes.CreateAsync(new FaxInput(
                "موضوع قديم", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));

            await faxes.UpdateAsync(faxId, new FaxInput(
                "موضوع جديد", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));

            var edits = await audit.SearchAsync(null, null, null, AuditAction.FaxEdit, null, 1);
            Assert.Equal(1, edits.TotalCount);
            Assert.Contains("موضوع قديم", edits.Items[0].Details);
            Assert.Contains("موضوع جديد", edits.Items[0].Details);
        }

        [Fact]
        public async Task Purge_NotTrashed_Throws()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, _, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));

            var faxId = await faxes.CreateAsync(new FaxInput(
                "نشط", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));

            await Assert.ThrowsAsync<InvalidOperationException>(() => faxes.PurgeAsync(new[] { faxId }));
        }

        [Fact]
        public async Task Create_AfterPurge_DoesNotReuseNumber()
        {
            await using var testDb = await TestDb.CreateAsync();
            var (sourceId, b1, _, _) = await SeedAsync(testDb);
            var audit = new AuditRepository(testDb.Db);
            var faxes = new FaxRepository(testDb.Db, audit, new AttachmentRepository(testDb.Db, audit));

            var fax1 = await faxes.CreateAsync(new FaxInput(
                "أول", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            var reg1 = (await faxes.GetAsync(fax1))!.RegistryNo;

            await faxes.TrashAsync(new[] { fax1 });
            await faxes.PurgeAsync(new[] { fax1 });

            var fax2 = await faxes.CreateAsync(new FaxInput(
                "ثاني", sourceId, null, null, new[] { new RecipientInput(b1, null, null) }, null));
            var reg2 = (await faxes.GetAsync(fax2))!.RegistryNo;

            Assert.NotEqual(reg1, reg2);
            Assert.EndsWith("-2", reg2);

            var purgeAudits = await audit.SearchAsync(null, null, null, AuditAction.FaxPurge, reg1, 1);
            Assert.Equal(1, purgeAudits.TotalCount);
        }

        private static async Task<(int SourceId, int B1, int B2, int SoldierId)> SeedAsync(TestDb testDb)
        {
            using var conn = await testDb.Db.OpenAsync();
            var sourceId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO sources (name) VALUES ('جهة'); SELECT LAST_INSERT_ID();");
            var b1 = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO branches (name, db_username, is_active) VALUES ('فرع 1', 'br_one', 1); SELECT LAST_INSERT_ID();");
            var b2 = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO branches (name, db_username, is_active) VALUES ('فرع 2', 'br_two', 1); SELECT LAST_INSERT_ID();");
            var soldierId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO soldiers (branch_id, name, mobile, discharge_date, is_discharged) VALUES (@b1, 'أحمد علي', '0101', CURDATE() + INTERVAL 30 DAY, 0); SELECT LAST_INSERT_ID();",
                new { b1 });
            return (sourceId, b1, b2, soldierId);
        }
    }
}
