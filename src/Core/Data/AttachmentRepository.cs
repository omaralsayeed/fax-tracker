using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Models;
using MySqlConnector;

namespace FaxTracker.Core.Data
{
    public sealed class AttachmentRepository
    {
        public const int ChunkSizeBytes = 1024 * 1024; // 1 MB

        private readonly Db _db;
        private readonly AuditRepository _audit;

        public AttachmentRepository(Db db, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<int> AddAsync(
            MySqlTransaction tx,
            int faxId,
            PreparedFile file,
            CancellationToken cancellationToken = default)
        {
            if (tx == null)
                throw new ArgumentNullException(nameof(tx));
            if (tx.Connection == null)
                throw new InvalidOperationException("Transaction is no longer associated with an open connection.");
            if (faxId <= 0)
                throw new ArgumentException("معرف الفاكس غير صالح.", nameof(faxId));
            if (file == null)
                throw new ArgumentNullException(nameof(file));
            if (string.IsNullOrWhiteSpace(file.Name))
                throw new ArgumentException("اسم المرفق مطلوب.", nameof(file));
            if (file.Data == null || file.Data.Length == 0)
                throw new ArgumentException("بيانات المرفق فارغة.", nameof(file));

            var attachmentId = await tx.Connection.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    @"INSERT INTO attachments (fax_id, file_name, type, size)
                      VALUES (@faxId, @fileName, @type, @size);
                      SELECT LAST_INSERT_ID();",
                    new
                    {
                        faxId,
                        fileName = file.Name.Trim(),
                        type = file.Type,
                        size = (long)file.Data.Length
                    },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            var seq = 0;
            for (var offset = 0; offset < file.Data.Length; offset += ChunkSizeBytes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var length = Math.Min(ChunkSizeBytes, file.Data.Length - offset);
                var chunk = new byte[length];
                Buffer.BlockCopy(file.Data, offset, chunk, 0, length);

                await tx.Connection.ExecuteAsync(
                    new CommandDefinition(
                        @"INSERT INTO attachment_chunks (attachment_id, seq, data)
                          VALUES (@attachmentId, @seq, @data);",
                        new { attachmentId, seq, data = chunk },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                seq++;
            }

            await _audit.WriteAsync(
                tx,
                AuditAction.AttachmentAdd,
                "fax",
                faxId,
                new
                {
                    attachment_id = attachmentId,
                    file_name = file.Name.Trim(),
                    type = file.Type,
                    size = (long)file.Data.Length,
                    chunks = seq
                },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            return attachmentId;
        }

        public async Task<IReadOnlyList<AttachmentInfo>> ListAsync(int faxId, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<AttachmentInfo>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          fax_id AS FaxId,
                          file_name AS FileName,
                          type AS Type,
                          size AS Size
                      FROM attachments
                      WHERE fax_id = @faxId
                      ORDER BY id;",
                    new { faxId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }

        public async Task CopyToAsync(int attachmentId, Stream target, CancellationToken cancellationToken = default)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);

            var exists = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "SELECT COUNT(*) FROM attachments WHERE id = @attachmentId;",
                    new { attachmentId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (exists == 0)
                throw new InvalidOperationException("المرفق غير موجود.");

            var sequences = (await conn.QueryAsync<int>(
                new CommandDefinition(
                    @"SELECT seq
                      FROM attachment_chunks
                      WHERE attachment_id = @attachmentId
                      ORDER BY seq;",
                    new { attachmentId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            foreach (var seq in sequences)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var data = await conn.ExecuteScalarAsync<byte[]>(
                    new CommandDefinition(
                        @"SELECT data
                          FROM attachment_chunks
                          WHERE attachment_id = @attachmentId AND seq = @seq;",
                        new { attachmentId, seq },
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (data != null && data.Length > 0)
                    await target.WriteAsync(data, 0, data.Length, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task RemoveAsync(int attachmentId, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            await RemoveAsync(tx, attachmentId, expectedFaxId: null, cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        internal async Task RemoveAsync(
            MySqlTransaction tx,
            int attachmentId,
            int? expectedFaxId,
            CancellationToken cancellationToken)
        {
            if (tx.Connection == null)
                throw new InvalidOperationException("Transaction is no longer associated with an open connection.");

            var info = await tx.Connection.QuerySingleOrDefaultAsync<AttachmentInfo>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          fax_id AS FaxId,
                          file_name AS FileName,
                          type AS Type,
                          size AS Size
                      FROM attachments
                      WHERE id = @attachmentId
                      FOR UPDATE;",
                    new { attachmentId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("المرفق غير موجود.");

            if (expectedFaxId.HasValue && info.FaxId != expectedFaxId.Value)
                throw new InvalidOperationException("المرفق لا ينتمي إلى هذا الفاكس.");

            await tx.Connection.ExecuteAsync(
                new CommandDefinition(
                    "DELETE FROM attachments WHERE id = @attachmentId;",
                    new { attachmentId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.AttachmentRemove,
                "fax",
                info.FaxId,
                new
                {
                    attachment_id = info.Id,
                    file_name = info.FileName,
                    size = info.Size
                },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);
        }
    }
}
