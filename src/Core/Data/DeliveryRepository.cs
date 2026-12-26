using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Models;
using MySqlConnector;

namespace FaxTracker.Core.Data
{
    public sealed class DeliveryRepository
    {
        private readonly Db _db;
        private readonly AuditRepository _audit;

        public DeliveryRepository(Db db, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task DeliverAsync(
            int faxId,
            int branchId,
            int soldierId,
            DateTime? receivedAt,
            CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var soldierName = await ValidateActiveSoldierAsync(conn, tx, soldierId, branchId, cancellationToken).ConfigureAwait(false);

            var fax = await conn.QuerySingleOrDefaultAsync<FaxStatusRow>(
                new CommandDefinition(
                    "SELECT id AS Id, registry_no AS RegistryNo, deleted_at AS DeletedAt FROM faxes WHERE id = @faxId FOR UPDATE;",
                    new { faxId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("الفاكس غير موجود.");

            if (fax.DeletedAt.HasValue)
                throw new InvalidOperationException("لا يمكن تسليم فاكس محذوف.");

            var recipient = await conn.QuerySingleOrDefaultAsync<RecipientRow>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          received_at AS ReceivedAt,
                          receiver_soldier_id AS ReceiverSoldierId,
                          receiver_name AS ReceiverName
                      FROM fax_recipients
                      WHERE fax_id = @faxId AND branch_id = @branchId
                      FOR UPDATE;",
                    new { faxId, branchId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("هذا الفاكس غير موجه إلى الفرع المحدد.");

            var effectiveReceivedAt = receivedAt ?? await conn.ExecuteScalarAsync<DateTime>(
                new CommandDefinition("SELECT NOW();", transaction: tx, cancellationToken: cancellationToken)).ConfigureAwait(false);

            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"UPDATE fax_recipients
                      SET received_at = @receivedAt,
                          receiver_soldier_id = @soldierId,
                          receiver_name = @soldierName
                      WHERE id = @id;",
                    new
                    {
                        id = recipient.Id,
                        receivedAt = effectiveReceivedAt,
                        soldierId,
                        soldierName
                    },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.Delivery,
                "fax",
                faxId,
                new
                {
                    registry_no = fax.RegistryNo,
                    branch_id = branchId,
                    receiver_name = new { old = recipient.ReceiverName, @new = soldierName },
                    received_at = new
                    {
                        old = recipient.ReceivedAt?.ToString("yyyy-MM-dd HH:mm:ss"),
                        @new = effectiveReceivedAt.ToString("yyyy-MM-dd HH:mm:ss")
                    }
                },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<BulkResult> DeliverManyAsync(
            IReadOnlyList<int> faxIds,
            int branchId,
            int soldierId,
            DateTime? receivedAt,
            CancellationToken cancellationToken = default)
        {
            if (faxIds == null || faxIds.Count == 0)
                return new BulkResult(0, Array.Empty<SkippedFax>());

            var uniqueIds = faxIds.Distinct().ToList();
            var skipped = new List<SkippedFax>();
            var delivered = 0;

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var soldierName = await ValidateActiveSoldierAsync(conn, tx, soldierId, branchId, cancellationToken).ConfigureAwait(false);
            var effectiveReceivedAt = receivedAt ?? await conn.ExecuteScalarAsync<DateTime>(
                new CommandDefinition("SELECT NOW();", transaction: tx, cancellationToken: cancellationToken)).ConfigureAwait(false);

            foreach (var faxId in uniqueIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var fax = await conn.QuerySingleOrDefaultAsync<FaxStatusRow>(
                    new CommandDefinition(
                        "SELECT id AS Id, registry_no AS RegistryNo, deleted_at AS DeletedAt FROM faxes WHERE id = @faxId FOR UPDATE;",
                        new { faxId },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (fax == null)
                {
                    skipped.Add(new SkippedFax($"#{faxId}", "الفاكس غير موجود"));
                    continue;
                }

                if (fax.DeletedAt.HasValue)
                {
                    skipped.Add(new SkippedFax(fax.RegistryNo, "الفاكس محذوف"));
                    continue;
                }

                var recipient = await conn.QuerySingleOrDefaultAsync<RecipientRow>(
                    new CommandDefinition(
                        @"SELECT
                              id AS Id,
                              received_at AS ReceivedAt,
                              receiver_soldier_id AS ReceiverSoldierId,
                              receiver_name AS ReceiverName
                          FROM fax_recipients
                          WHERE fax_id = @faxId AND branch_id = @branchId
                          FOR UPDATE;",
                        new { faxId, branchId },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (recipient == null)
                {
                    skipped.Add(new SkippedFax(fax.RegistryNo, "الفاكس غير موجه لهذا الفرع"));
                    continue;
                }

                // Plan decision: bulk delivery skips faxes already delivered to that branch so an earlier receiver is never overwritten.
                if (recipient.ReceivedAt.HasValue)
                {
                    skipped.Add(new SkippedFax(fax.RegistryNo, "تم تسليمه مسبقاً لهذا الفرع"));
                    continue;
                }

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        @"UPDATE fax_recipients
                          SET received_at = @receivedAt,
                              receiver_soldier_id = @soldierId,
                              receiver_name = @soldierName
                          WHERE id = @id;",
                        new
                        {
                            id = recipient.Id,
                            receivedAt = effectiveReceivedAt,
                            soldierId,
                            soldierName
                        },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    AuditAction.Delivery,
                    "fax",
                    faxId,
                    new
                    {
                        registry_no = fax.RegistryNo,
                        branch_id = branchId,
                        bulk = true,
                        receiver_name = new { old = (string?)null, @new = soldierName },
                        received_at = new { old = (string?)null, @new = effectiveReceivedAt.ToString("yyyy-MM-dd HH:mm:ss") }
                    },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);

                delivered++;
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new BulkResult(delivered, skipped);
        }

        internal static async Task<string> ValidateActiveSoldierAsync(
            MySqlConnection conn,
            MySqlTransaction tx,
            int soldierId,
            int branchId,
            CancellationToken cancellationToken)
        {
            var soldier = await conn.QuerySingleOrDefaultAsync<SoldierValidationRow>(
                new CommandDefinition(
                    @"SELECT
                          branch_id AS BranchId,
                          name AS Name,
                          is_discharged AS IsDischarged
                      FROM soldiers
                      WHERE id = @soldierId
                      FOR UPDATE;",
                    new { soldierId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("المجند غير موجود.");

            if (soldier.BranchId != branchId)
                throw new InvalidOperationException("المجند لا ينتمي إلى هذا الفرع.");

            if (soldier.IsDischarged)
                throw new InvalidOperationException("تم تسريح هذا المجند ولا يمكن تسجيل الاستلام باسمه.");

            return soldier.Name;
        }

        private sealed class SoldierValidationRow
        {
            public int BranchId { get; set; }
            public string Name { get; set; } = string.Empty;
            public bool IsDischarged { get; set; }
        }

        private sealed class FaxStatusRow
        {
            public int Id { get; set; }
            public string RegistryNo { get; set; } = string.Empty;
            public DateTime? DeletedAt { get; set; }
        }

        private sealed class RecipientRow
        {
            public long Id { get; set; }
            public DateTime? ReceivedAt { get; set; }
            public int? ReceiverSoldierId { get; set; }
            public string? ReceiverName { get; set; }
        }
    }
}
