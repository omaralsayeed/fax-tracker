using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Models;
using MySqlConnector;
using Newtonsoft.Json;

namespace FaxTracker.Core.Data
{
    public sealed class AuditRepository
    {
        public const int PageSize = 50;

        public sealed record AuditContext(string Actor, string MachineName);

        private static readonly System.Threading.AsyncLocal<AuditContext?> AmbientContext = new System.Threading.AsyncLocal<AuditContext?>();

        public static AuditContext? CurrentContext
        {
            get => AmbientContext.Value;
            set => AmbientContext.Value = value;
        }

        public static IDisposable UseContext(string actor, string machineName)
        {
            var previous = AmbientContext.Value;
            AmbientContext.Value = new AuditContext(actor, machineName);
            return new AuditContextScope(previous);
        }

        private sealed class AuditContextScope : IDisposable
        {
            private readonly AuditContext? _previous;
            private bool _disposed;

            public AuditContextScope(AuditContext? previous)
            {
                _previous = previous;
            }

            public void Dispose()
            {
                if (_disposed)
                    return;
                _disposed = true;
                AmbientContext.Value = _previous;
            }
        }

        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Include,
            StringEscapeHandling = StringEscapeHandling.Default
        };

        private readonly Db _db;

        public AuditRepository(Db db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public static string? SerializeDetails(object? details)
        {
            if (details == null)
                return null;

            return JsonConvert.SerializeObject(details, JsonSettings);
        }

        public static string EscapeLikePattern(string value, char escapeChar = '!')
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            var sb = new StringBuilder(value.Length);
            foreach (var ch in value)
            {
                if (ch == escapeChar || ch == '%' || ch == '_')
                    sb.Append(escapeChar);
                sb.Append(ch);
            }

            return sb.ToString();
        }

        public Task WriteAsync(
            MySqlTransaction tx,
            AuditAction action,
            string entity,
            int? entityId,
            object? details = null)
        {
            return WriteAsync(tx, action, entity, entityId, details, actorOverride: null, CancellationToken.None);
        }

        public async Task WriteAsync(
            MySqlTransaction tx,
            AuditAction action,
            string entity,
            int? entityId,
            object? details,
            string? actorOverride,
            CancellationToken cancellationToken = default)
        {
            if (tx == null)
                throw new ArgumentNullException(nameof(tx));
            if (tx.Connection == null)
                throw new InvalidOperationException("Transaction is no longer associated with an open connection.");
            if (string.IsNullOrWhiteSpace(entity))
                throw new ArgumentException("Entity name cannot be empty.", nameof(entity));

            var ambient = AmbientContext.Value;
            var effectiveActor = actorOverride ?? ambient?.Actor;
            var effectiveMachine = !string.IsNullOrWhiteSpace(ambient?.MachineName)
                ? ambient!.MachineName
                : Environment.MachineName;

            var json = SerializeDetails(details);
            var sql = effectiveActor == null
                ? @"INSERT INTO audit_log (at, actor, machine_name, action, entity, entity_id, details)
                    VALUES (NOW(), SUBSTRING_INDEX(USER(), '@', 1), @machineName, @action, @entity, @entityId, @details);"
                : @"INSERT INTO audit_log (at, actor, machine_name, action, entity, entity_id, details)
                    VALUES (NOW(), @actor, @machineName, @action, @entity, @entityId, @details);";

            var command = new CommandDefinition(
                sql,
                new
                {
                    actor = effectiveActor,
                    machineName = effectiveMachine,
                    action = action.ToString(),
                    entity = entity.Trim(),
                    entityId,
                    details = json
                },
                transaction: tx,
                cancellationToken: cancellationToken);

            await tx.Connection.ExecuteAsync(command).ConfigureAwait(false);
        }

        public async Task<Page<AuditEntry>> SearchAsync(
            DateTime? from,
            DateTime? to,
            string? actor,
            AuditAction? action,
            string? registryNo,
            int page,
            CancellationToken cancellationToken = default)
        {
            if (page < 1)
                throw new ArgumentOutOfRangeException(nameof(page), "Page number must be 1 or greater.");

            var conditions = new List<string>();
            var parameters = new DynamicParameters();
            var joinFaxes = false;

            if (from.HasValue)
            {
                conditions.Add("a.at >= @from");
                parameters.Add("from", from.Value.Date);
            }

            if (to.HasValue)
            {
                conditions.Add("a.at < @toExclusive");
                parameters.Add("toExclusive", to.Value.Date.AddDays(1));
            }

            if (!string.IsNullOrWhiteSpace(actor))
            {
                conditions.Add("a.actor = @actor");
                parameters.Add("actor", actor!.Trim());
            }

            if (action.HasValue)
            {
                conditions.Add("a.action = @action");
                parameters.Add("action", action.Value.ToString());
            }

            if (!string.IsNullOrWhiteSpace(registryNo))
            {
                joinFaxes = true;
                var escaped = EscapeLikePattern(registryNo!.Trim());
                conditions.Add("(f.registry_no LIKE @registryPattern ESCAPE '!' OR a.details LIKE @registryPattern ESCAPE '!')");
                parameters.Add("registryPattern", $"%{escaped}%");
            }

            var joinSql = joinFaxes
                ? "LEFT JOIN faxes f ON a.entity = 'fax' AND a.entity_id = f.id"
                : string.Empty;

            var whereSql = conditions.Count > 0
                ? "WHERE " + string.Join(" AND ", conditions)
                : string.Empty;

            parameters.Add("limit", PageSize);
            parameters.Add("offset", (page - 1) * PageSize);

            var countSql = $"SELECT COUNT(*) FROM audit_log a {joinSql} {whereSql};";
            var dataSql = $@"SELECT
                    a.id AS Id,
                    a.at AS At,
                    a.actor AS Actor,
                    a.machine_name AS MachineName,
                    a.action AS ActionText,
                    a.entity AS Entity,
                    a.entity_id AS EntityId,
                    a.details AS Details
                FROM audit_log a
                {joinSql}
                {whereSql}
                ORDER BY a.at DESC, a.id DESC
                LIMIT @limit OFFSET @offset;";

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var total = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(countSql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);

            var rows = await conn.QueryAsync<AuditRow>(
                new CommandDefinition(dataSql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);

            var items = rows.Select(MapRow).ToList();
            return new Page<AuditEntry>(items, total);
        }

        private static AuditEntry MapRow(AuditRow row)
        {
            if (!Enum.TryParse<AuditAction>(row.ActionText, ignoreCase: false, out var action))
                throw new InvalidOperationException($"Unknown audit action '{row.ActionText}' in audit_log row {row.Id}.");

            return new AuditEntry(
                row.Id,
                row.At,
                row.Actor,
                row.MachineName,
                action,
                row.Entity,
                row.EntityId,
                row.Details);
        }

        private sealed class AuditRow
        {
            public long Id { get; set; }
            public DateTime At { get; set; }
            public string Actor { get; set; } = string.Empty;
            public string MachineName { get; set; } = string.Empty;
            public string ActionText { get; set; } = string.Empty;
            public string Entity { get; set; } = string.Empty;
            public int? EntityId { get; set; }
            public string? Details { get; set; }
        }
    }
}
