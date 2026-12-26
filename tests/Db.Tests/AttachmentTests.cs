using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class AttachmentTests
    {
        [Fact]
        public async Task RoundTrip_3_5MB_Uses4Chunks_SameSha256()
        {
            await using var testDb = await TestDb.CreateAsync();
            var audit = new AuditRepository(testDb.Db);
            var attachments = new AttachmentRepository(testDb.Db, audit);
            var faxes = new FaxRepository(testDb.Db, audit, attachments);

            int sourceId, branchId;
            using (var conn = await testDb.Db.OpenAsync())
            {
                sourceId = await conn.ExecuteScalarAsync<int>(
                    "INSERT INTO sources (name) VALUES ('جهة'); SELECT LAST_INSERT_ID();");
                branchId = await conn.ExecuteScalarAsync<int>(
                    "INSERT INTO branches (name, db_username, is_active) VALUES ('فرع', 'br_att', 1); SELECT LAST_INSERT_ID();");
            }

            var data = new byte[(int)(3.5 * 1024 * 1024)];
            new Random(42).NextBytes(data);
            var file = new PreparedFile("scan.pdf", "application/pdf", data);

            var faxId = await faxes.CreateAsync(
                new FaxInput("فاكس بمرفق", sourceId, null, null, new[] { new RecipientInput(branchId, null, null) }, null),
                new[] { file });

            var list = await attachments.ListAsync(faxId);
            Assert.Single(list);

            using (var conn = await testDb.Db.OpenAsync())
            {
                var chunkCount = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM attachment_chunks WHERE attachment_id = @id;",
                    new { id = list[0].Id });
                Assert.Equal(4, chunkCount);
            }

            using var output = new MemoryStream();
            await attachments.CopyToAsync(list[0].Id, output);

            Assert.Equal(ComputeSha256(data), ComputeSha256(output.ToArray()));
        }

        [Fact]
        public async Task Create_WhenSecondFileFails_NoFaxNoChunksSaved()
        {
            await using var testDb = await TestDb.CreateAsync();
            var audit = new AuditRepository(testDb.Db);
            var attachments = new AttachmentRepository(testDb.Db, audit);
            var faxes = new FaxRepository(testDb.Db, audit, attachments);

            int sourceId, branchId;
            using (var conn = await testDb.Db.OpenAsync())
            {
                sourceId = await conn.ExecuteScalarAsync<int>(
                    "INSERT INTO sources (name) VALUES ('جهة'); SELECT LAST_INSERT_ID();");
                branchId = await conn.ExecuteScalarAsync<int>(
                    "INSERT INTO branches (name, db_username, is_active) VALUES ('فرع', 'br_fail', 1); SELECT LAST_INSERT_ID();");
            }

            var validFile = new PreparedFile("ok.pdf", "application/pdf", new byte[] { 1, 2, 3, 4 });
            var invalidFile = new PreparedFile("empty.pdf", "application/pdf", Array.Empty<byte>());

            await Assert.ThrowsAsync<ArgumentException>(() => faxes.CreateAsync(
                new FaxInput("فاكس فاشل", sourceId, null, null, new[] { new RecipientInput(branchId, null, null) }, null),
                new[] { validFile, invalidFile }));

            using (var conn = await testDb.Db.OpenAsync())
            {
                Assert.Equal(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM faxes;"));
                Assert.Equal(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM attachments;"));
                Assert.Equal(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM attachment_chunks;"));
                Assert.Equal(0, await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM audit_log;"));
            }
        }

        private static string ComputeSha256(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes));
        }
    }
}
