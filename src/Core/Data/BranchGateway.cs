using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Documents;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Data
{
    public sealed class BranchGateway
    {
        private readonly Db _db;

        public BranchGateway(Db db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<BranchLoginResult> LoginAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var row = await conn.QuerySingleAsync<LoginRow>(
                new CommandDefinition(
                    "sp_branch_login",
                    new { p_machine_name = Environment.MachineName },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return new BranchLoginResult(
                new Branch(row.Id, row.Name, row.DbUsername, row.IsActive),
                row.SchemaVersion);
        }

        public async Task<Page<FaxRow>> ListFaxesAsync(
            FaxFilter? filter,
            bool includeOthers,
            bool presentationsOnly,
            int page,
            CancellationToken cancellationToken = default)
        {
            if (page < 1)
                throw new ArgumentOutOfRangeException(nameof(page), "Page number must be 1 or greater.");

            var branchIdsCsv = filter?.BranchIds != null && filter.BranchIds.Count > 0
                ? string.Join(",", filter.BranchIds.Distinct())
                : null;

            var sourceIdsCsv = filter?.SourceIds != null && filter.SourceIds.Count > 0
                ? string.Join(",", filter.SourceIds.Distinct())
                : null;

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var grid = await conn.QueryMultipleAsync(
                new CommandDefinition(
                    "sp_branch_list_faxes",
                    new
                    {
                        p_text = filter?.Text,
                        p_from = filter?.From?.Date,
                        p_to = filter?.To?.Date,
                        p_branch_ids_csv = branchIdsCsv,
                        p_source_ids_csv = sourceIdsCsv,
                        p_delivered = filter?.Delivered,
                        p_seen = filter?.Seen,
                        p_has_presentation = filter?.HasPresentation,
                        p_include_others = includeOthers,
                        p_presentations_only = presentationsOnly,
                        p_page = page
                    },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            var total = await grid.ReadSingleAsync<int>().ConfigureAwait(false);
            var items = (await grid.ReadAsync<FaxRowDto>().ConfigureAwait(false))
                .Select(r => r.ToModel())
                .ToList();
            return new Page<FaxRow>(items, total);
        }

        public async Task<FaxDetails?> GetFaxAsync(int id, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var grid = await conn.QueryMultipleAsync(
                new CommandDefinition(
                    "sp_branch_get_fax",
                    new { p_fax_id = id, p_machine_name = Environment.MachineName },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            var fax = await grid.ReadSingleOrDefaultAsync<FaxHeaderRow>().ConfigureAwait(false);
            var presentation = await grid.ReadSingleOrDefaultAsync<Presentation>().ConfigureAwait(false);
            var recipients = (await grid.ReadAsync<FaxRecipientInfo>().ConfigureAwait(false)).ToList();
            var attachments = (await grid.ReadAsync<AttachmentInfo>().ConfigureAwait(false)).ToList();

            if (fax == null)
                return null;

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

        public async Task<byte[]?> ReadChunkAsync(int attachmentId, int seq, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            return await conn.ExecuteScalarAsync<byte[]?>(
                new CommandDefinition(
                    "sp_branch_read_chunk",
                    new { p_attachment_id = attachmentId, p_seq = seq },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<Soldier>> ListSoldiersAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<Soldier>(
                new CommandDefinition(
                    "sp_branch_list_soldiers",
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }

        public async Task DeliverAsync(
            int faxId,
            int soldierId,
            DateTime? receivedAt,
            CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            await conn.ExecuteAsync(
                new CommandDefinition(
                    "sp_branch_deliver",
                    new
                    {
                        p_fax_id = faxId,
                        p_soldier_id = soldierId,
                        p_received_at = receivedAt,
                        p_machine_name = Environment.MachineName
                    },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<NewFaxNotification>> NewSinceAsync(
            long lastRecipientId,
            CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<NewFaxNotification>(
                new CommandDefinition(
                    "sp_branch_new_since",
                    new { p_last_recipient_id = lastRecipientId },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }

        public async Task LogAsync(AuditAction action, int faxId, CancellationToken cancellationToken = default)
        {
            if (action != AuditAction.Download && action != AuditAction.Print && action != AuditAction.Export)
                throw new ArgumentException("الفرع مسموح له بتسجيل التحميل أو الطباعة أو التصدير فقط.", nameof(action));

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            await conn.ExecuteAsync(
                new CommandDefinition(
                    "sp_branch_log",
                    new
                    {
                        p_action = action.ToString(),
                        p_fax_id = faxId,
                        p_machine_name = Environment.MachineName
                    },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<DateTime> ServerNowAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            return await conn.ExecuteScalarAsync<DateTime>(
                new CommandDefinition(
                    "sp_branch_server_now",
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<Branch>> ListBranchesAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<Branch>(
                new CommandDefinition(
                    "sp_branch_list_branches",
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }

        public async Task<IReadOnlyList<Source>> ListSourcesAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<Source>(
                new CommandDefinition(
                    "sp_branch_list_sources",
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }

        public async Task<byte[]?> GetSettingAsync(string key, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("مفتاح الإعداد مطلوب.", nameof(key));

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            return await conn.ExecuteScalarAsync<byte[]?>(
                new CommandDefinition(
                    "sp_branch_get_setting",
                    new { p_key = key.Trim() },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public Task<byte[]?> GetLogoAsync(CancellationToken cancellationToken = default) =>
            GetSettingAsync(SettingsRepository.LogoKey, cancellationToken);

        public async Task<int> GetReminderMinutesAsync(CancellationToken cancellationToken = default)
        {
            var raw = await GetSettingAsync(SettingsRepository.ReminderMinutesKey, cancellationToken).ConfigureAwait(false);
            if (raw == null || raw.Length == 0)
                return 30;

            var text = System.Text.Encoding.UTF8.GetString(raw).Trim();
            return int.TryParse(text, out var minutes) && minutes >= 0 ? minutes : 30;
        }

        public async Task<byte[]> GetTemplateAsync(TemplateType type, CancellationToken cancellationToken = default)
        {
            var key = type == TemplateType.Fax ? "fax" : "presentation";
            using (var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false))
            {
                var bytes = await conn.ExecuteScalarAsync<byte[]?>(
                    new CommandDefinition(
                        "sp_branch_get_template",
                        new { p_type = key },
                        commandType: CommandType.StoredProcedure,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (bytes != null && bytes.Length > 0)
                    return bytes;
            }

            return TemplateRepository.ReadDefaultBytes(type, Path.Combine(AppContext.BaseDirectory, "templates"));
        }

        public async Task CopyAttachmentToAsync(int attachmentId, Stream target, CancellationToken cancellationToken = default)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            for (var seq = 0; ; seq++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var chunk = await conn.ExecuteScalarAsync<byte[]?>(
                    new CommandDefinition(
                        "sp_branch_read_chunk",
                        new { p_attachment_id = attachmentId, p_seq = seq },
                        commandType: CommandType.StoredProcedure,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);

                if (chunk == null || chunk.Length == 0)
                    break;

                await target.WriteAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false);
                if (chunk.Length < AttachmentRepository.ChunkSizeBytes)
                    break;
            }
        }

        private sealed class LoginRow
        {
            public int Id { get; set; }
            public string Name { get; set; } = string.Empty;
            public string DbUsername { get; set; } = string.Empty;
            public bool IsActive { get; set; }
            public int SchemaVersion { get; set; }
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
