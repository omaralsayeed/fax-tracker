using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Data
{
    public sealed class SoldierRepository
    {
        private readonly Db _db;
        private readonly AuditRepository _audit;

        public SoldierRepository(Db db, AuditRepository audit)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<int> AddAsync(Soldier soldier, CancellationToken cancellationToken = default)
        {
            if (soldier == null)
                throw new ArgumentNullException(nameof(soldier));
            if (soldier.BranchId <= 0)
                throw new ArgumentException("الفرع غير صالح.", nameof(soldier));
            if (string.IsNullOrWhiteSpace(soldier.Name))
                throw new ArgumentException("اسم المجند مطلوب.", nameof(soldier));

            var name = soldier.Name.Trim();
            var mobile = string.IsNullOrWhiteSpace(soldier.Mobile) ? null : soldier.Mobile!.Trim();
            var dischargeDate = soldier.DischargeDate.Date;

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var id = await conn.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    @"INSERT INTO soldiers (branch_id, name, mobile, discharge_date, is_discharged)
                      VALUES (@branchId, @name, @mobile, @dischargeDate, 0);
                      SELECT LAST_INSERT_ID();",
                    new { branchId = soldier.BranchId, name, mobile, dischargeDate },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "soldier",
                id,
                new
                {
                    operation = "add",
                    branch_id = soldier.BranchId,
                    name,
                    discharge_date = dischargeDate.ToString("yyyy-MM-dd")
                },
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return id;
        }

        public async Task UpdateAsync(Soldier soldier, CancellationToken cancellationToken = default)
        {
            if (soldier == null)
                throw new ArgumentNullException(nameof(soldier));
            if (soldier.Id <= 0)
                throw new ArgumentException("معرف المجند غير صالح.", nameof(soldier));
            if (string.IsNullOrWhiteSpace(soldier.Name))
                throw new ArgumentException("اسم المجند مطلوب.", nameof(soldier));

            var name = soldier.Name.Trim();
            var mobile = string.IsNullOrWhiteSpace(soldier.Mobile) ? null : soldier.Mobile!.Trim();
            var dischargeDate = soldier.DischargeDate.Date;

            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var existing = await conn.QuerySingleOrDefaultAsync<Soldier>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          branch_id AS BranchId,
                          name AS Name,
                          mobile AS Mobile,
                          discharge_date AS DischargeDate,
                          is_discharged AS IsDischarged
                      FROM soldiers
                      WHERE id = @id
                      FOR UPDATE;",
                    new { id = soldier.Id },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)
                ?? throw new InvalidOperationException("المجند غير موجود.");

            if (existing.IsDischarged)
                throw new InvalidOperationException("لا يمكن تعديل بيانات مجند تم تسريحه.");

            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"UPDATE soldiers
                      SET name = @name,
                          mobile = @mobile,
                          discharge_date = @dischargeDate
                      WHERE id = @id;",
                    new { id = soldier.Id, name, mobile, dischargeDate },
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            var changes = new Dictionary<string, object>();
            if (!string.Equals(existing.Name, name, StringComparison.Ordinal))
                changes["name"] = new { old = existing.Name, @new = name };
            if (!string.Equals(existing.Mobile, mobile, StringComparison.Ordinal))
                changes["mobile"] = new { old = existing.Mobile, @new = mobile };
            if (existing.DischargeDate.Date != dischargeDate)
                changes["discharge_date"] = new
                {
                    old = existing.DischargeDate.ToString("yyyy-MM-dd"),
                    @new = dischargeDate.ToString("yyyy-MM-dd")
                };

            await _audit.WriteAsync(
                tx,
                AuditAction.SettingsChange,
                "soldier",
                soldier.Id,
                changes,
                actorOverride: null,
                cancellationToken).ConfigureAwait(false);

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<Soldier>> ListActiveAsync(int branchId, CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<Soldier>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          branch_id AS BranchId,
                          name AS Name,
                          mobile AS Mobile,
                          discharge_date AS DischargeDate,
                          is_discharged AS IsDischarged
                      FROM soldiers
                      WHERE branch_id = @branchId
                        AND is_discharged = 0
                      ORDER BY name;",
                    new { branchId },
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToList();
        }

        public async Task<Dictionary<int, int>> GetActiveCountsByBranchAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await conn.QueryAsync<BranchSoldierCountRow>(
                new CommandDefinition(
                    @"SELECT branch_id AS BranchId, COUNT(*) AS SoldierCount
                      FROM soldiers
                      WHERE is_discharged = 0
                      GROUP BY branch_id;",
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.ToDictionary(r => r.BranchId, r => (int)r.SoldierCount);
        }

        private sealed class BranchSoldierCountRow
        {
            public int BranchId { get; set; }
            public long SoldierCount { get; set; }
        }

        public async Task<int> DischargeDueAsync(CancellationToken cancellationToken = default)
        {
            using var conn = await _db.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var due = (await conn.QueryAsync<Soldier>(
                new CommandDefinition(
                    @"SELECT
                          id AS Id,
                          branch_id AS BranchId,
                          name AS Name,
                          mobile AS Mobile,
                          discharge_date AS DischargeDate,
                          is_discharged AS IsDischarged
                      FROM soldiers
                      WHERE is_discharged = 0
                        AND discharge_date <= CURDATE()
                      FOR UPDATE;",
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

            if (due.Count == 0)
            {
                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return 0;
            }

            await conn.ExecuteAsync(
                new CommandDefinition(
                    @"UPDATE soldiers
                      SET is_discharged = 1,
                          mobile = NULL
                      WHERE is_discharged = 0
                        AND discharge_date <= CURDATE();",
                    transaction: tx,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            foreach (var soldier in due)
            {
                await _audit.WriteAsync(
                    tx,
                    AuditAction.Discharge,
                    "soldier",
                    soldier.Id,
                    new
                    {
                        name = soldier.Name,
                        branch_id = soldier.BranchId,
                        discharge_date = soldier.DischargeDate.ToString("yyyy-MM-dd"),
                        is_discharged = new { old = false, @new = true },
                        mobile_erased = true
                    },
                    actorOverride: "system",
                    cancellationToken).ConfigureAwait(false);
            }

            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return due.Count;
        }
    }
}
