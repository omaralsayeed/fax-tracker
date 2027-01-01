using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Models;
using FaxTracker.Core.Services;
using MySqlConnector;

namespace FaxTracker.Core.Data
{
    public sealed class FaxRepository
    {
        public const int PageSize = 50;

        private readonly Db _db;
        private readonly AuditRepository _audit;
        private readonly AttachmentRepository _attachments;

        public FaxRepository(Db db, AuditRepository audit, AttachmentRepository attachments)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
            _attachments = attachments ?? throw new ArgumentNullException(nameof(attachments));
        }

        public async Task<int> CreateAsync(
            FaxInput input,
            IReadOnlyList<PreparedFile>? files = null,
            CancellationToken cancellationToken = default)
        {
            EnsureValidInput(input);

            const int maxAttempts = 25;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await CreateOnceAsync(input, files, cancellationToken).ConfigureAwait(false);
                }
                catch (MySqlException ex) when (attempt < maxAttempts && (ex.Number == 1020 || ex.Number == 1213))
                {
                    // MariaDB InnoDB can raise 1020 (Record has changed) or 1213 (Deadlock) on concurrent daily_counters upserts.
                    var jitterMs = (Guid.NewGuid().GetHashCode() & 0x1F) + 5;
                    await Task.Delay(Math.Min(attempt * 8 + jitterMs, 150), cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private async Task<int> CreateOnceAsync(
            FaxInput input,
            IReadOnlyList<PreparedFile>? files,
            CancellationToken cancellationToken)
        {
            var subject = input.Subject.Trim();
            var headEndorsement = NormalizeOptional(input.HeadEndorsement);
            var deputyEndorsement = NormalizeOptional(input.DeputyEndorsement);
            var hasPresentation = input.Presentation != null;

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var sourceName = await conn.ExecuteScalarAsync<string?>(
                new CommandDefinition(
                    "SELECT name FROM sources WHERE id = @sourceId;",
                    new { sourceId = input.SourceId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("جهة الوارد غير موجودة.");

            var serverNow = await conn.ExecuteScalarAsync<DateTime>(
                new CommandDefinition("SELECT NOW();", transaction: tx, cancellationToken: cancellationToken)).ConfigureAwait(false);

            var day = serverNow.Date;
            var dailyNo = await conn.ExecuteScalarAsync<long>(
                new CommandDefinition(
                    @"INSERT INTO daily_counters (day, last_no)
                      VALUES (@day, LAST_INSERT_ID(1))
                      ON DUPLICATE KEY UPDATE last_no = LAST_INSERT_ID(last_no + 1);
                      SELECT LAST_INSERT_ID();",
                    new { day },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            var registryNo = $"{day:yyyy-MM-dd}-{dailyNo}";

            var faxId = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    @"INSERT INTO faxes
                          (registry_no, subject, source_id, source_name, head_endorsement, deputy_endorsement, has_presentation, created_at, is_archived, deleted_at)
                      VALUES
                          (@registryNo, @subject, @sourceId, @sourceName, @headEndorsement, @deputyEndorsement, @hasPresentation, @createdAt, 0, NULL);
                      SELECT LAST_INSERT_ID();",
                    new
                    {
                        registryNo,
                        subject,
                        sourceId = input.SourceId,
                        sourceName,
                        headEndorsement,
                        deputyEndorsement,
                        hasPresentation,
                        createdAt = serverNow
                    },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            foreach (var recipient in input.Recipients)
            {
                await EnsureActiveBranchExistsAsync(conn, tx, recipient.BranchId, cancellationToken).ConfigureAwait(false);

                string? receiverName = null;
                DateTime? receivedAt = recipient.ReceivedAt;

                if (recipient.SoldierId.HasValue)
                {
                    receiverName = await DeliveryRepository.ValidateActiveSoldierAsync(
                        conn, tx, recipient.SoldierId.Value, recipient.BranchId, cancellationToken).ConfigureAwait(false);
                    receivedAt ??= serverNow;
                }

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        @"INSERT INTO fax_recipients
                              (fax_id, branch_id, received_at, receiver_soldier_id, receiver_name, assigned_at)
                          VALUES
                              (@faxId, @branchId, @receivedAt, @soldierId, @receiverName, @assignedAt);",
                        new
                        {
                            faxId,
                            branchId = recipient.BranchId,
                            receivedAt,
                            soldierId = recipient.SoldierId,
                            receiverName,
                            assignedAt = serverNow
                        },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            if (input.Presentation != null)
            {
                await conn.ExecuteAsync(
                    new CommandDefinition(
                        @"INSERT INTO presentations (fax_id, presenter, scheduled_at, notes, presented_at)
                          VALUES (@faxId, @presenter, @scheduledAt, @notes, NULL);",
                        new
                        {
                            faxId,
                            presenter = NormalizeOptional(input.Presentation.Presenter),
                            scheduledAt = input.Presentation.ScheduledAt,
                            notes = NormalizeOptional(input.Presentation.Notes)
                        },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            if (files != null)
            {
                foreach (var file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await _attachments.AddAsync(tx, faxId, file, cancellationToken).ConfigureAwait(false);
                }
            }

            await _audit.WriteAsync(
                tx,
                AuditAction.FaxAdd,
                "fax",
                faxId,
                new
                {
                    registry_no = registryNo,
                    subject,
                    source_id = input.SourceId,
                    source_name = sourceName,
                    branch_ids = input.Recipients.Select(r => r.BranchId).ToList(),
                    has_presentation = hasPresentation,
                    attachment_count = files?.Count ?? 0
                },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return faxId;
        }

        public async Task<string> PreviewNextRegistryNoAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var serverNow = await conn.ExecuteScalarAsync<DateTime>(
                new CommandDefinition("SELECT NOW();", cancellationToken: cancellationToken)).ConfigureAwait(false);
            var day = serverNow.Date;
            var lastNo = await conn.ExecuteScalarAsync<long?>(
                new CommandDefinition(
                    "SELECT last_no FROM daily_counters WHERE day = @day;",
                    new { day },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            return $"{day:yyyy-MM-dd}-{(lastNo ?? 0) + 1}";
        }

        public async Task<FaxDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);

            var fax = await conn.QuerySingleOrDefaultAsync<FaxHeaderRow>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          registry_no AS RegistryNo,
                          subject AS Subject,
                          source_id AS SourceId,
                          source_name AS SourceName,
                          head_endorsement AS HeadEndorsement,
                          deputy_endorsement AS DeputyEndorsement,
                          has_presentation AS HasPresentation,
                          created_at AS CreatedAt,
                          is_archived AS IsArchived,
                          deleted_at AS DeletedAt
                      FROM faxes
                      WHERE id = @id;",
                    new { id },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (fax == null)
                return null;

            Presentation? presentation = null;
            if (fax.HasPresentation)
            {
                presentation = await conn.QuerySingleOrDefaultAsync<Presentation>(
                    new CommandDefinition(
                        @"SELECT
                              presenter AS Presenter,
                              scheduled_at AS ScheduledAt,
                              notes AS Notes,
                              presented_at AS PresentedAt
                          FROM presentations
                          WHERE fax_id = @id;",
                        new { id },
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            var recipients = (await conn.QueryAsync<FaxRecipientInfo>(
                new CommandDefinition(
                    @"SELECT
                          fr.id AS Id,
                          fr.fax_id AS FaxId,
                          fr.branch_id AS BranchId,
                          b.name AS BranchName,
                          fr.received_at AS ReceivedAt,
                          fr.receiver_soldier_id AS ReceiverSoldierId,
                          fr.receiver_name AS ReceiverName,
                          fr.assigned_at AS AssignedAt,
                          fv.first_seen_at AS FirstSeenAt,
                          fv.last_seen_at AS LastSeenAt
                      FROM fax_recipients fr
                      INNER JOIN branches b ON b.id = fr.branch_id
                      LEFT JOIN fax_views fv ON fv.fax_id = fr.fax_id AND fv.branch_id = fr.branch_id
                      WHERE fr.fax_id = @id
                      ORDER BY b.name;",
                    new { id },
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            var attachments = (await conn.QueryAsync<AttachmentInfo>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          fax_id AS FaxId,
                          file_name AS FileName,
                          type AS Type,
                          size AS Size
                      FROM attachments
                      WHERE fax_id = @id
                      ORDER BY id;",
                    new { id },
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            return new FaxDetails(
                fax.Id,
                fax.RegistryNo,
                fax.Subject,
                fax.SourceId,
                fax.SourceName,
                fax.HeadEndorsement,
                fax.DeputyEndorsement,
                fax.HasPresentation,
                fax.CreatedAt,
                fax.IsArchived,
                fax.DeletedAt,
                presentation,
                recipients,
                attachments);
        }

        public async Task UpdateAsync(
            int id,
            FaxInput input,
            IReadOnlyList<PreparedFile>? added = null,
            IReadOnlyList<int>? removed = null,
            CancellationToken cancellationToken = default)
        {
            EnsureValidInput(input);

            var subject = input.Subject.Trim();
            var headEndorsement = NormalizeOptional(input.HeadEndorsement);
            var deputyEndorsement = NormalizeOptional(input.DeputyEndorsement);
            var hasPresentation = input.Presentation != null;

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var existing = await conn.QuerySingleOrDefaultAsync<FaxHeaderRow>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          registry_no AS RegistryNo,
                          subject AS Subject,
                          source_id AS SourceId,
                          source_name AS SourceName,
                          head_endorsement AS HeadEndorsement,
                          deputy_endorsement AS DeputyEndorsement,
                          has_presentation AS HasPresentation,
                          created_at AS CreatedAt,
                          is_archived AS IsArchived,
                          deleted_at AS DeletedAt
                      FROM faxes
                      WHERE id = @id
                      FOR UPDATE;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("الفاكس غير موجود.");

            if (existing.DeletedAt.HasValue)
                throw new InvalidOperationException("لا يمكن تعديل فاكس محذوف.");

            var sourceName = await conn.ExecuteScalarAsync<string?>(
                new CommandDefinition(
                    "SELECT name FROM sources WHERE id = @sourceId;",
                    new { sourceId = input.SourceId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("جهة الوارد غير موجودة.");

            var existingPresentation = existing.HasPresentation
                ? await conn.QuerySingleOrDefaultAsync<Presentation>(
                    new CommandDefinition(
                        @"SELECT presenter AS Presenter, scheduled_at AS ScheduledAt, notes AS Notes, presented_at AS PresentedAt
                          FROM presentations
                          WHERE fax_id = @id
                          FOR UPDATE;",
                        new { id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false)
                : null;

            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"UPDATE faxes
                      SET subject = @subject,
                          source_id = @sourceId,
                          source_name = @sourceName,
                          head_endorsement = @headEndorsement,
                          deputy_endorsement = @deputyEndorsement,
                          has_presentation = @hasPresentation
                      WHERE id = @id;",
                    new
                    {
                        id,
                        subject,
                        sourceId = input.SourceId,
                        sourceName,
                        headEndorsement,
                        deputyEndorsement,
                        hasPresentation
                    },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            // Diff recipients: keep untouched rows intact so recipient id, delivery, and views survive edits.
            var existingBranchIds = (await conn.QueryAsync<int>(
                new CommandDefinition(
                    "SELECT branch_id FROM fax_recipients WHERE fax_id = @id FOR UPDATE;",
                    new { id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToHashSet();

            var desiredBranchIds = input.Recipients.Select(r => r.BranchId).ToHashSet();
            var removedBranches = existingBranchIds.Except(desiredBranchIds).ToList();
            var addedRecipients = input.Recipients.Where(r => !existingBranchIds.Contains(r.BranchId)).ToList();

            if (removedBranches.Count > 0)
            {
                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "DELETE FROM fax_recipients WHERE fax_id = @id AND branch_id IN @branchIds;",
                        new { id, branchIds = removedBranches },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            if (addedRecipients.Count > 0)
            {
                var serverNow = await conn.ExecuteScalarAsync<DateTime>(
                    new CommandDefinition("SELECT NOW();", transaction: tx, cancellationToken: cancellationToken)).ConfigureAwait(false);

                foreach (var recipient in addedRecipients)
                {
                    await EnsureActiveBranchExistsAsync(conn, tx, recipient.BranchId, cancellationToken).ConfigureAwait(false);

                    string? receiverName = null;
                    DateTime? receivedAt = recipient.ReceivedAt;

                    if (recipient.SoldierId.HasValue)
                    {
                        receiverName = await DeliveryRepository.ValidateActiveSoldierAsync(
                            conn, tx, recipient.SoldierId.Value, recipient.BranchId, cancellationToken).ConfigureAwait(false);
                        receivedAt ??= serverNow;
                    }

                    await conn.ExecuteAsync(
                        new CommandDefinition(
                            @"INSERT INTO fax_recipients
                                  (fax_id, branch_id, received_at, receiver_soldier_id, receiver_name, assigned_at)
                              VALUES
                                  (@faxId, @branchId, @receivedAt, @soldierId, @receiverName, @assignedAt);",
                            new
                            {
                                faxId = id,
                                branchId = recipient.BranchId,
                                receivedAt,
                                soldierId = recipient.SoldierId,
                                receiverName,
                                assignedAt = serverNow
                            },
                            transaction: tx,
                            cancellationToken: cancellationToken)).ConfigureAwait(false);
                }
            }

            if (input.Presentation != null)
            {
                var presenter = NormalizeOptional(input.Presentation.Presenter);
                var notes = NormalizeOptional(input.Presentation.Notes);

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        @"INSERT INTO presentations (fax_id, presenter, scheduled_at, notes, presented_at)
                          VALUES (@faxId, @presenter, @scheduledAt, @notes, NULL)
                          ON DUPLICATE KEY UPDATE
                              presenter = VALUES(presenter),
                              scheduled_at = VALUES(scheduled_at),
                              notes = VALUES(notes);",
                        new
                        {
                            faxId = id,
                            presenter,
                            scheduledAt = input.Presentation.ScheduledAt,
                            notes
                        },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
            }
            else if (existingPresentation != null)
            {
                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "DELETE FROM presentations WHERE fax_id = @id;",
                        new { id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            if (removed != null)
            {
                foreach (var attachmentId in removed.Distinct())
                {
                    await _attachments.RemoveAsync(tx, attachmentId, expectedFaxId: id, cancellationToken).ConfigureAwait(false);
                }
            }

            if (added != null)
            {
                foreach (var file in added)
                {
                    await _attachments.AddAsync(tx, id, file, cancellationToken).ConfigureAwait(false);
                }
            }

            var changes = BuildEditChanges(
                existing,
                existingPresentation,
                subject,
                input.SourceId,
                sourceName,
                headEndorsement,
                deputyEndorsement,
                input.Presentation,
                removedBranches,
                addedRecipients.Select(r => r.BranchId).ToList(),
                removed?.Distinct().ToList(),
                added?.Select(f => f.Name).ToList());

            await _audit.WriteAsync(
                tx,
                AuditAction.FaxEdit,
                "fax",
                id,
                new { registry_no = existing.RegistryNo, changes },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task SetArchivedAsync(IReadOnlyList<int> ids, bool archived, CancellationToken cancellationToken = default)
        {
            if (ids == null || ids.Count == 0)
                return;

            var uniqueIds = ids.Distinct().ToList();
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var rows = (await conn.QueryAsync<FaxStatusRow>(
                new CommandDefinition(
                    @"SELECT id AS Id, registry_no AS RegistryNo, is_archived AS IsArchived, deleted_at AS DeletedAt
                      FROM faxes
                      WHERE id IN @ids
                      FOR UPDATE;",
                    new { ids = uniqueIds },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            foreach (var row in rows)
            {
                if (row.DeletedAt.HasValue || row.IsArchived == archived)
                    continue;

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "UPDATE faxes SET is_archived = @archived WHERE id = @id;",
                        new { id = row.Id, archived },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    archived ? AuditAction.FaxArchive : AuditAction.FaxRestore,
                    "fax",
                    row.Id,
                    new
                    {
                        registry_no = row.RegistryNo,
                        is_archived = new { old = row.IsArchived, @new = archived }
                    },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task TrashAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
        {
            if (ids == null || ids.Count == 0)
                return;

            var uniqueIds = ids.Distinct().ToList();
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var rows = (await conn.QueryAsync<FaxStatusRow>(
                new CommandDefinition(
                    @"SELECT id AS Id, registry_no AS RegistryNo, is_archived AS IsArchived, deleted_at AS DeletedAt
                      FROM faxes
                      WHERE id IN @ids
                      FOR UPDATE;",
                    new { ids = uniqueIds },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            foreach (var row in rows)
            {
                if (row.DeletedAt.HasValue)
                    continue;

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "UPDATE faxes SET deleted_at = NOW() WHERE id = @id;",
                        new { id = row.Id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    AuditAction.FaxDelete,
                    "fax",
                    row.Id,
                    new { registry_no = row.RegistryNo },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task RestoreAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
        {
            if (ids == null || ids.Count == 0)
                return;

            var uniqueIds = ids.Distinct().ToList();
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var rows = (await conn.QueryAsync<FaxStatusRow>(
                new CommandDefinition(
                    @"SELECT id AS Id, registry_no AS RegistryNo, is_archived AS IsArchived, deleted_at AS DeletedAt
                      FROM faxes
                      WHERE id IN @ids
                      FOR UPDATE;",
                    new { ids = uniqueIds },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            foreach (var row in rows)
            {
                if (!row.DeletedAt.HasValue)
                    continue;

                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "UPDATE faxes SET deleted_at = NULL WHERE id = @id;",
                        new { id = row.Id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    AuditAction.FaxRestore,
                    "fax",
                    row.Id,
                    new { registry_no = row.RegistryNo, restored_from_trash = true },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task PurgeAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
        {
            if (ids == null || ids.Count == 0)
                return;

            var uniqueIds = ids.Distinct().ToList();
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var rows = (await conn.QueryAsync<FaxPurgeRow>(
                new CommandDefinition(
                    @"SELECT id AS Id, registry_no AS RegistryNo, subject AS Subject, deleted_at AS DeletedAt
                      FROM faxes
                      WHERE id IN @ids
                      FOR UPDATE;",
                    new { ids = uniqueIds },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            var notTrashed = rows.FirstOrDefault(r => !r.DeletedAt.HasValue);
            if (notTrashed != null)
                throw new InvalidOperationException($"لا يمكن الحذف النهائي للفاكس {notTrashed.RegistryNo} قبل نقله إلى سلة المحذوفات.");

            foreach (var row in rows)
            {
                await conn.ExecuteAsync(
                    new CommandDefinition(
                        "DELETE FROM faxes WHERE id = @id;",
                        new { id = row.Id },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                await _audit.WriteAsync(
                    tx,
                    AuditAction.FaxPurge,
                    "fax",
                    row.Id,
                    new { registry_no = row.RegistryNo, subject = row.Subject },
                    actorOverride: null,
                    cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task MarkPresentedAsync(int faxId, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var fax = await conn.QuerySingleOrDefaultAsync<FaxStatusRow>(
                new CommandDefinition(
                    "SELECT id AS Id, registry_no AS RegistryNo, is_archived AS IsArchived, deleted_at AS DeletedAt FROM faxes WHERE id = @faxId FOR UPDATE;",
                    new { faxId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("الفاكس غير موجود.");

            if (fax.DeletedAt.HasValue)
                throw new InvalidOperationException("لا يمكن تأشير عرض لفاكس محذوف.");

            var updated = await conn.ExecuteAsync(
                new CommandDefinition(
                    "UPDATE presentations SET presented_at = NOW() WHERE fax_id = @faxId AND presented_at IS NULL;",
                    new { faxId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (updated == 0)
            {
                var exists = await conn.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        "SELECT COUNT(*) FROM presentations WHERE fax_id = @faxId;",
                        new { faxId },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (exists == 0)
                    throw new InvalidOperationException("هذا الفاكس ليس له عرض شخصي.");

                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            await _audit.WriteAsync(
                tx,
                AuditAction.Presented,
                "fax",
                faxId,
                new { registry_no = fax.RegistryNo },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<Page<FaxRow>> SearchAsync(
            FaxScope scope,
            FaxFilter? filter,
            bool presentationsOnly,
            int page,
            CancellationToken cancellationToken = default)
        {
            if (page < 1)
                throw new ArgumentOutOfRangeException(nameof(page), "Page number must be 1 or greater.");

            var whereConditions = new List<string>();
            var havingConditions = new List<string>();
            var parameters = new DynamicParameters();

            switch (scope)
            {
                case FaxScope.Active:
                    whereConditions.Add("f.deleted_at IS NULL AND f.is_archived = 0");
                    break;
                case FaxScope.Archived:
                    whereConditions.Add("f.deleted_at IS NULL AND f.is_archived = 1");
                    break;
                case FaxScope.Trash:
                    whereConditions.Add("f.deleted_at IS NOT NULL");
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(scope));
            }

            if (presentationsOnly)
                whereConditions.Add("f.has_presentation = 1");

            if (filter != null)
            {
                if (!string.IsNullOrWhiteSpace(filter.Text))
                {
                    var escaped = AuditRepository.EscapeLikePattern(filter.Text!.Trim());
                    whereConditions.Add("(f.subject LIKE @textPattern ESCAPE '!' OR f.registry_no LIKE @textPattern ESCAPE '!')");
                    parameters.Add("textPattern", $"%{escaped}%");
                }

                if (filter.From.HasValue)
                {
                    whereConditions.Add("f.created_at >= @from");
                    parameters.Add("from", filter.From.Value.Date);
                }

                if (filter.To.HasValue)
                {
                    whereConditions.Add("f.created_at < @toExclusive");
                    parameters.Add("toExclusive", filter.To.Value.Date.AddDays(1));
                }

                if (filter.BranchIds != null && filter.BranchIds.Count > 0)
                {
                    whereConditions.Add(
                        "EXISTS (SELECT 1 FROM fax_recipients brf WHERE brf.fax_id = f.id AND brf.branch_id IN @branchIds)");
                    parameters.Add("branchIds", filter.BranchIds.Distinct().ToList());
                }

                if (filter.SourceIds != null && filter.SourceIds.Count > 0)
                {
                    whereConditions.Add("f.source_id IN @sourceIds");
                    parameters.Add("sourceIds", filter.SourceIds.Distinct().ToList());
                }

                if (filter.HasPresentation.HasValue)
                {
                    whereConditions.Add("f.has_presentation = @hasPresentation");
                    parameters.Add("hasPresentation", filter.HasPresentation.Value);
                }

                if (filter.Delivered.HasValue)
                {
                    // Plan decision: "Delivered" means ALL recipient branches received the fax.
                    havingConditions.Add(filter.Delivered.Value
                        ? "(RecipientCount > 0 AND DeliveredCount = RecipientCount)"
                        : "(RecipientCount > 0 AND DeliveredCount < RecipientCount)");
                }

                if (filter.Seen.HasValue)
                {
                    // Plan decision: "Seen" means ALL recipient branches viewed the fax.
                    havingConditions.Add(filter.Seen.Value
                        ? "(RecipientCount > 0 AND SeenCount = RecipientCount)"
                        : "(RecipientCount > 0 AND SeenCount < RecipientCount)");
                }
            }

            var whereSql = "WHERE " + string.Join(" AND ", whereConditions);
            var havingSql = havingConditions.Count > 0
                ? "HAVING " + string.Join(" AND ", havingConditions)
                : string.Empty;

            var innerSql = $@"SELECT
                    f.id AS Id,
                    f.registry_no AS RegistryNo,
                    f.subject AS Subject,
                    f.source_name AS SourceName,
                    COALESCE(GROUP_CONCAT(b.name ORDER BY b.name SEPARATOR '، '), '') AS BranchNames,
                    COUNT(DISTINCT CASE WHEN fr.received_at IS NOT NULL THEN fr.branch_id END) AS DeliveredCount,
                    COUNT(DISTINCT fv.branch_id) AS SeenCount,
                    COUNT(DISTINCT fr.branch_id) AS RecipientCount,
                    p.scheduled_at AS ScheduledAt,
                    p.presented_at AS PresentedAt,
                    f.created_at AS CreatedAt
                FROM faxes f
                LEFT JOIN fax_recipients fr ON fr.fax_id = f.id
                LEFT JOIN branches b ON b.id = fr.branch_id
                LEFT JOIN fax_views fv ON fv.fax_id = fr.fax_id AND fv.branch_id = fr.branch_id
                LEFT JOIN presentations p ON p.fax_id = f.id
                {whereSql}
                GROUP BY f.id, f.registry_no, f.subject, f.source_name, p.scheduled_at, p.presented_at, f.created_at
                {havingSql}";

            parameters.Add("limit", PageSize);
            parameters.Add("offset", (page - 1) * PageSize);

            var countSql = $"SELECT COUNT(*) FROM ({innerSql}) sub;";
            var dataSql = $"{innerSql} ORDER BY f.created_at DESC, f.id DESC LIMIT @limit OFFSET @offset;";

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var total = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(countSql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);

            var items = (await conn.QueryAsync<FaxRowDto>(
                new CommandDefinition(dataSql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false))
                .Select(r => r.ToModel())
                .ToList();

            return new Page<FaxRow>(items, total);
        }

        private static void EnsureValidInput(FaxInput input)
        {
            var errors = FaxValidator.Validate(input);
            if (errors.Count > 0)
                throw new ArgumentException(string.Join(Environment.NewLine, errors), nameof(input));
        }

        private static string? NormalizeOptional(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
        }

        private static async Task EnsureActiveBranchExistsAsync(
            MySqlConnection conn,
            MySqlTransaction tx,
            int branchId,
            CancellationToken cancellationToken)
        {
            var isActive = await conn.ExecuteScalarAsync<bool?>(
                new CommandDefinition(
                    "SELECT is_active FROM branches WHERE id = @branchId;",
                    new { branchId },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (!isActive.HasValue)
                throw new InvalidOperationException("أحد الأفرع المختارة غير موجود.");
            if (!isActive.Value)
                throw new InvalidOperationException("لا يمكن إرسال فاكس إلى فرع معطل.");
        }

        private static Dictionary<string, object> BuildEditChanges(
            FaxHeaderRow existing,
            Presentation? existingPresentation,
            string newSubject,
            int newSourceId,
            string newSourceName,
            string? newHead,
            string? newDeputy,
            Presentation? newPresentation,
            IReadOnlyList<int> removedBranches,
            IReadOnlyList<int> addedBranches,
            IReadOnlyList<int>? removedAttachments,
            IReadOnlyList<string>? addedAttachments)
        {
            var changes = new Dictionary<string, object>();

            if (!string.Equals(existing.Subject, newSubject, StringComparison.Ordinal))
                changes["subject"] = new { old = existing.Subject, @new = newSubject };
            if (existing.SourceId != newSourceId || !string.Equals(existing.SourceName, newSourceName, StringComparison.Ordinal))
                changes["source"] = new { old = existing.SourceName, @new = newSourceName };
            if (!string.Equals(existing.HeadEndorsement, newHead, StringComparison.Ordinal))
                changes["head_endorsement"] = new { old = existing.HeadEndorsement, @new = newHead };
            if (!string.Equals(existing.DeputyEndorsement, newDeputy, StringComparison.Ordinal))
                changes["deputy_endorsement"] = new { old = existing.DeputyEndorsement, @new = newDeputy };

            if (removedBranches.Count > 0 || addedBranches.Count > 0)
                changes["branches"] = new { removed = removedBranches, added = addedBranches };

            if (existingPresentation == null && newPresentation != null)
            {
                changes["presentation"] = new
                {
                    old = (object?)null,
                    @new = new
                    {
                        presenter = NormalizeOptional(newPresentation.Presenter),
                        scheduled_at = newPresentation.ScheduledAt.ToString("yyyy-MM-dd HH:mm:ss"),
                        notes = NormalizeOptional(newPresentation.Notes)
                    }
                };
            }
            else if (existingPresentation != null && newPresentation == null)
            {
                changes["presentation"] = new
                {
                    old = new
                    {
                        presenter = existingPresentation.Presenter,
                        scheduled_at = existingPresentation.ScheduledAt.ToString("yyyy-MM-dd HH:mm:ss"),
                        notes = existingPresentation.Notes
                    },
                    @new = (object?)null
                };
            }
            else if (existingPresentation != null && newPresentation != null)
            {
                var pChanges = new Dictionary<string, object>();
                var np = NormalizeOptional(newPresentation.Presenter);
                var nn = NormalizeOptional(newPresentation.Notes);
                if (!string.Equals(existingPresentation.Presenter, np, StringComparison.Ordinal))
                    pChanges["presenter"] = new { old = existingPresentation.Presenter, @new = np };
                if (existingPresentation.ScheduledAt != newPresentation.ScheduledAt)
                    pChanges["scheduled_at"] = new
                    {
                        old = existingPresentation.ScheduledAt.ToString("yyyy-MM-dd HH:mm:ss"),
                        @new = newPresentation.ScheduledAt.ToString("yyyy-MM-dd HH:mm:ss")
                    };
                if (!string.Equals(existingPresentation.Notes, nn, StringComparison.Ordinal))
                    pChanges["notes"] = new { old = existingPresentation.Notes, @new = nn };
                if (pChanges.Count > 0)
                    changes["presentation"] = pChanges;
            }

            if ((removedAttachments != null && removedAttachments.Count > 0) ||
                (addedAttachments != null && addedAttachments.Count > 0))
            {
                changes["attachments"] = new
                {
                    removed_ids = removedAttachments ?? Array.Empty<int>(),
                    added_names = addedAttachments ?? Array.Empty<string>()
                };
            }

            return changes;
        }

        private sealed class FaxHeaderRow
        {
            public int Id { get; set; }
            public string RegistryNo { get; set; } = string.Empty;
            public string Subject { get; set; } = string.Empty;
            public int? SourceId { get; set; }
            public string SourceName { get; set; } = string.Empty;
            public string? HeadEndorsement { get; set; }
            public string? DeputyEndorsement { get; set; }
            public bool HasPresentation { get; set; }
            public DateTime CreatedAt { get; set; }
            public bool IsArchived { get; set; }
            public DateTime? DeletedAt { get; set; }
        }

        private sealed class FaxStatusRow
        {
            public int Id { get; set; }
            public string RegistryNo { get; set; } = string.Empty;
            public bool IsArchived { get; set; }
            public DateTime? DeletedAt { get; set; }
        }

        private sealed class FaxPurgeRow
        {
            public int Id { get; set; }
            public string RegistryNo { get; set; } = string.Empty;
            public string Subject { get; set; } = string.Empty;
            public DateTime? DeletedAt { get; set; }
        }
    }
}
