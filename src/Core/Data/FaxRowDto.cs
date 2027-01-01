using System;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Data
{
    /// <summary>
    /// Internal Dapper materialization target for FaxRow queries where MariaDB
    /// aggregate COUNT(...) columns return Int64.
    /// </summary>
    internal sealed class FaxRowDto
    {
        public int Id { get; set; }
        public string RegistryNo { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string SourceName { get; set; } = string.Empty;
        public string BranchNames { get; set; } = string.Empty;
        public int DeliveredCount { get; set; }
        public int SeenCount { get; set; }
        public int RecipientCount { get; set; }
        public DateTime? ScheduledAt { get; set; }
        public DateTime? PresentedAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? ReceiverNames { get; set; }

        public FaxRow ToModel() => new FaxRow(
            Id,
            RegistryNo,
            Subject,
            SourceName,
            BranchNames,
            DeliveredCount,
            SeenCount,
            RecipientCount,
            ScheduledAt,
            PresentedAt,
            CreatedAt,
            ReceiverNames ?? string.Empty);
    }
}
