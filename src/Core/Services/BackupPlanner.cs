using System;
using System.Collections.Generic;
using System.Linq;

namespace FaxTracker.Core.Services
{
    public enum BackupKind
    {
        Full,
        Incremental
    }

    /// <summary>
    /// A successfully completed backup folder, relative to the backup root.
    /// </summary>
    public sealed record BackupInfo(string Folder, BackupKind Kind, DateTime TakenAt);

    /// <summary>
    /// Next backup decision plus the folders that may be deleted once a full backup succeeds.
    /// </summary>
    public sealed record BackupPlan(
        BackupKind Kind,
        string? BaseFolder,
        IReadOnlyList<string> FoldersToDelete);

    /// <summary>
    /// Backup schedule and retention rules:
    /// a full backup every 7 days, incremental backups on the other days, and the last
    /// 4 weekly chains kept (the new full backup plus the 3 newest existing chains).
    /// Whole chains are always deleted together; incrementals are never left without their full.
    /// </summary>
    public static class BackupPlanner
    {
        public const int FullEveryDays = 7;
        public const int KeepWeeks = 4;
        public const int MaxExistingChainsKept = KeepWeeks - 1;

        public static BackupPlan Next(IReadOnlyList<BackupInfo> existing, DateTime now)
        {
            var ordered = (existing ?? Array.Empty<BackupInfo>())
                .Where(b => b != null && !string.IsNullOrWhiteSpace(b.Folder))
                .OrderBy(b => b.TakenAt)
                .ThenBy(b => b.Folder, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var lastFull = ordered.LastOrDefault(b => b.Kind == BackupKind.Full);
            var requiresFull = lastFull == null
                || now.Date < lastFull.TakenAt.Date
                || (now.Date - lastFull.TakenAt.Date).TotalDays >= FullEveryDays;

            if (!requiresFull)
            {
                var baseFolder = ordered.Count > 0 ? ordered[ordered.Count - 1].Folder : lastFull!.Folder;
                return new BackupPlan(BackupKind.Incremental, baseFolder, Array.Empty<string>());
            }

            var deletions = ComputeRetentionDeletions(ordered);
            return new BackupPlan(BackupKind.Full, null, deletions);
        }

        /// <summary>
        /// Retention folders are only eligible for deletion when the planned full backup succeeded.
        /// A failed full backup deletes nothing.
        /// </summary>
        public static IReadOnlyList<string> DeletionsAfter(BackupPlan plan, bool fullSucceeded)
        {
            if (plan == null || plan.Kind != BackupKind.Full || !fullSucceeded)
                return Array.Empty<string>();
            return plan.FoldersToDelete ?? Array.Empty<string>();
        }

        /// <summary>
        /// Builds chains from existing backups: each full backup starts a chain and every
        /// following incremental belongs to the most recent full. Incrementals that precede
        /// any full cannot be restored and are removed alongside old chains.
        /// </summary>
        public static IReadOnlyList<IReadOnlyList<BackupInfo>> BuildChains(IReadOnlyList<BackupInfo> existing)
        {
            var ordered = (existing ?? Array.Empty<BackupInfo>())
                .Where(b => b != null && !string.IsNullOrWhiteSpace(b.Folder))
                .OrderBy(b => b.TakenAt)
                .ThenBy(b => b.Folder, StringComparer.OrdinalIgnoreCase);

            var chains = new List<List<BackupInfo>>();
            foreach (var backup in ordered)
            {
                if (backup.Kind == BackupKind.Full)
                    chains.Add(new List<BackupInfo> { backup });
                else if (chains.Count > 0)
                    chains[chains.Count - 1].Add(backup);
            }

            return chains.Select(c => (IReadOnlyList<BackupInfo>)c).ToList();
        }

        private static IReadOnlyList<string> ComputeRetentionDeletions(IReadOnlyList<BackupInfo> ordered)
        {
            var deletions = new List<string>();

            // Orphan incrementals (no full backup before them) can never be restored.
            var seenFull = false;
            foreach (var backup in ordered)
            {
                if (backup.Kind == BackupKind.Full)
                {
                    seenFull = true;
                    break;
                }
                deletions.Add(backup.Folder);
            }

            if (!seenFull)
                return deletions;

            var chains = BuildChains(ordered);
            if (chains.Count > MaxExistingChainsKept)
            {
                var chainsToDelete = chains
                    .Take(chains.Count - MaxExistingChainsKept)
                    .SelectMany(c => c)
                    .Select(b => b.Folder);
                deletions.AddRange(chainsToDelete);
            }

            return deletions.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
