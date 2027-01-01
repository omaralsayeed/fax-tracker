using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using FaxTracker.Core.Models;

namespace FaxTracker.Api.Services
{
    public sealed class ApiBranchFaxService
    {
        private const int PageSize = FaxRepository.PageSize;
        private readonly Db _db;
        private readonly AuditRepository _audit;

        public ApiBranchFaxService(Db db, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<Page<FaxRow>> ListFaxesAsync(
            int branchId,
            FaxFilter? filter,
            bool includeOthers,
            bool presentationsOnly,
            int page,
            CancellationToken cancellationToken = default)
        {
            if (page < 1)
                throw new ArgumentOutOfRangeException(nameof(page), "رقم الصفحة يجب أن يكون 1 أو أكبر.");

            var conditions = new List<string> { "f.deleted_at IS NULL" };
            var parameters = new DynamicParameters();
            parameters.Add("branchId", branchId);

            if (!includeOthers)
            {
                conditions.Add("EXISTS (SELECT 1 FROM fax_recipients own_r WHERE own_r.fax_id = f.id AND own_r.branch_id = @branchId)");
            }

            if (presentationsOnly)
                conditions.Add("f.has_presentation = 1");

            if (!string.IsNullOrWhiteSpace(filter?.Text))
            {
                var escaped = AuditRepository.EscapeLikePattern(filter!.Text!.Trim());
                conditions.Add("(f.subject LIKE @pattern ESCAPE '!' OR f.registry_no LIKE @pattern ESCAPE '!')");
                parameters.Add("pattern", $"%{escaped}%");
            }

            if (filter?.From.HasValue == true)
            {
                conditions.Add("f.created_at >= @from");
                parameters.Add("from", filter.From.Value.Date);
            }

            if (filter?.To.HasValue == true)
            {
                conditions.Add("f.created_at < @toExclusive");
                parameters.Add("toExclusive", filter.To.Value.Date.AddDays(1));
            }

            if (filter?.BranchIds != null && filter.BranchIds.Count > 0)
            {
                conditions.Add("EXISTS (SELECT 1 FROM fax_recipients bf WHERE bf.fax_id = f.id AND bf.branch_id IN @filterBranchIds)");
                parameters.Add("filterBranchIds", filter.BranchIds.Distinct().ToArray());
            }

            if (filter?.SourceIds != null && filter.SourceIds.Count > 0)
            {
                conditions.Add("f.source_id IN @filterSourceIds");
                parameters.Add("filterSourceIds", filter.SourceIds.Distinct().ToArray());
            }

            if (filter?.HasPresentation.HasValue == true)
            {
                conditions.Add("f.has_presentation = @hasPresentation");
                parameters.Add("hasPresentation", filter.HasPresentation.Value);
            }

            if (filter?.Delivered.HasValue == true)
            {
                conditions.Add(filter.Delivered.Value
                    ? "EXISTS (SELECT 1 FROM fax_recipients dr WHERE dr.fax_id = f.id AND dr.branch_id = @branchId AND dr.received_at IS NOT NULL)"
                    : "EXISTS (SELECT 1 FROM fax_recipients dr WHERE dr.fax_id = f.id AND dr.branch_id = @branchId AND dr.received_at IS NULL)");
            }

            if (filter?.Seen.HasValue == true)
            {
                conditions.Add(filter.Seen.Value
                    ? "EXISTS (SELECT 1 FROM fax_views sv WHERE sv.fax_id = f.id AND sv.branch_id = @branchId)"
                    : "NOT EXISTS (SELECT 1 FROM fax_views sv WHERE sv.fax_id = f.id AND sv.branch_id = @branchId)");
            }

            var whereSql = "WHERE " + string.Join(" AND ", conditions);
            parameters.Add("limit", PageSize);
            parameters.Add("offset", (page - 1) * PageSize);

            var countSql = $"SELECT COUNT(*) FROM faxes f {whereSql};";
            var dataSql = $@"SELECT
                    f.id AS Id,
                    f.registry_no AS RegistryNo,
                    f.subject AS Subject,
                    f.source_name AS SourceName,
                    COALESCE(GROUP_CONCAT(b.name ORDER BY b.name SEPARATOR '، '), '') AS BranchNames,
                    COALESCE(GROUP_CONCAT(DISTINCT CASE WHEN fr.received_at IS NOT NULL THEN COALESCE(NULLIF(fr.receiver_name, ''), rs.name) END ORDER BY CASE WHEN fr.received_at IS NOT NULL THEN COALESCE(NULLIF(fr.receiver_name, ''), rs.name) END SEPARATOR '، '), '') AS ReceiverNames,
                    COUNT(DISTINCT CASE WHEN fr.received_at IS NOT NULL THEN fr.branch_id END) AS DeliveredCount,
                    COUNT(DISTINCT fv.branch_id) AS SeenCount,
                    COUNT(DISTINCT fr.branch_id) AS RecipientCount,
                    p.scheduled_at AS ScheduledAt,
                    p.presented_at AS PresentedAt,
                    f.created_at AS CreatedAt
                FROM faxes f
                LEFT JOIN fax_recipients fr ON fr.fax_id = f.id
                LEFT JOIN branches b ON b.id = fr.branch_id
                LEFT JOIN soldiers rs ON rs.id = fr.receiver_soldier_id
                LEFT JOIN fax_views fv ON fv.fax_id = fr.fax_id AND fv.branch_id = fr.branch_id
                LEFT JOIN presentations p ON p.fax_id = f.id
                {whereSql}
                GROUP BY f.id, f.registry_no, f.subject, f.source_name, p.scheduled_at, p.presented_at, f.created_at
                ORDER BY f.created_at DESC, f.id DESC
                LIMIT @limit OFFSET @offset;";

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var total = await conn.ExecuteScalarAsync<int>(new CommandDefinition(countSql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
            var rows = await conn.QueryAsync<FaxRowDto>(new CommandDefinition(dataSql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
            return new Page<FaxRow>(rows.Select(r => r.ToModel()).ToList(), total);
        }

        public async Task<FaxDetails?> GetFaxAsync(int branchId, int faxId, CancellationToken cancellationToken = default)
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
                      WHERE id = @faxId AND deleted_at IS NULL;",
                    new { faxId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (fax == null)
                return null;

            using (var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
            {
                var seen = await conn.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        "SELECT COUNT(*) FROM fax_views WHERE fax_id = @faxId AND branch_id = @branchId FOR UPDATE;",
                        new { faxId, branchId },
                        transaction: tx,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (seen == 0)
                {
                    await conn.ExecuteAsync(
                        new CommandDefinition(
                            "INSERT INTO fax_views (fax_id, branch_id, first_seen_at, last_seen_at) VALUES (@faxId, @branchId, NOW(), NOW());",
                            new { faxId, branchId },
                            transaction: tx,
                            cancellationToken: cancellationToken)).ConfigureAwait(false);

                    await _audit.WriteAsync(
                        tx,
                        AuditAction.FirstView,
                        "fax",
                        faxId,
                        new { registry_no = fax.RegistryNo, branch_id = branchId },
                        actorOverride: null,
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await conn.ExecuteAsync(
                        new CommandDefinition(
                            "UPDATE fax_views SET last_seen_at = NOW() WHERE fax_id = @faxId AND branch_id = @branchId;",
                            new { faxId, branchId },
                            transaction: tx,
                            cancellationToken: cancellationToken)).ConfigureAwait(false);
                }

                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            var presentation = await conn.QuerySingleOrDefaultAsync<Presentation>(
                new CommandDefinition(
                    @"SELECT
                        presenter AS Presenter,
                        scheduled_at AS ScheduledAt,
                        notes AS Notes,
                        presented_at AS PresentedAt
                      FROM presentations
                      WHERE fax_id = @faxId;",
                    new { faxId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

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
                      WHERE fr.fax_id = @faxId
                      ORDER BY b.name;",
                    new { faxId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            var attachments = (await conn.QueryAsync<AttachmentInfo>(
                new CommandDefinition(
                    @"SELECT id AS Id, fax_id AS FaxId, file_name AS FileName, `type` AS Type, `size` AS Size
                      FROM attachments
                      WHERE fax_id = @faxId
                      ORDER BY id;",
                    new { faxId },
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

        public async Task<IReadOnlyList<NewFaxNotification>> NewSinceAsync(
            int branchId,
            long lastRecipientId,
            CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<NewFaxNotification>(
                new CommandDefinition(
                    @"SELECT
                        fr.id AS RecipientId,
                        f.id AS FaxId,
                        f.registry_no AS RegistryNo,
                        f.subject AS Subject,
                        fr.assigned_at AS AssignedAt
                      FROM fax_recipients fr
                      INNER JOIN faxes f ON f.id = fr.fax_id
                      WHERE fr.branch_id = @branchId
                        AND fr.id > @lastRecipientId
                        AND f.deleted_at IS NULL
                      ORDER BY fr.id ASC;",
                    new { branchId, lastRecipientId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }

        public async Task<AttachmentInfo?> GetVisibleAttachmentAsync(int attachmentId, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            return await conn.QuerySingleOrDefaultAsync<AttachmentInfo>(
                new CommandDefinition(
                    @"SELECT a.id AS Id, a.fax_id AS FaxId, a.file_name AS FileName, a.`type` AS Type, a.`size` AS Size
                      FROM attachments a
                      INNER JOIN faxes f ON f.id = a.fax_id
                      WHERE a.id = @attachmentId AND f.deleted_at IS NULL;",
                    new { attachmentId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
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
    }
}
