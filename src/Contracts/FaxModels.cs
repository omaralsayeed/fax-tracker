using System;
using System.Collections.Generic;

namespace FaxTracker.Core.Models
{
    public sealed record PreparedFile(string Name, string Type, byte[] Data);

    public sealed record AttachmentInfo(
        int Id,
        int FaxId,
        string FileName,
        string Type,
        long Size);

    public sealed record FaxRecipientInfo(
        long Id,
        int FaxId,
        int BranchId,
        string BranchName,
        DateTime? ReceivedAt,
        int? ReceiverSoldierId,
        string? ReceiverName,
        DateTime AssignedAt,
        DateTime? FirstSeenAt,
        DateTime? LastSeenAt);

    public sealed record FaxDetails(
        int Id,
        string RegistryNo,
        string Subject,
        int? SourceId,
        string SourceName,
        string? HeadEndorsement,
        string? DeputyEndorsement,
        bool HasPresentation,
        DateTime CreatedAt,
        bool IsArchived,
        DateTime? DeletedAt,
        Presentation? Presentation,
        IReadOnlyList<FaxRecipientInfo> Recipients,
        IReadOnlyList<AttachmentInfo> Attachments);

    public sealed record FaxRow(
        int Id,
        string RegistryNo,
        string Subject,
        string SourceName,
        string BranchNames,
        int DeliveredCount,
        int SeenCount,
        int RecipientCount,
        DateTime? ScheduledAt,
        DateTime? PresentedAt,
        DateTime CreatedAt,
        string ReceiverNames = "");

    public sealed record SkippedFax(string RegistryNo, string Reason);

    public sealed record BulkResult(int Delivered, IReadOnlyList<SkippedFax> Skipped);

    public sealed record BranchLoginResult(Branch Branch, int SchemaVersion);

    public sealed record NewFaxNotification(long RecipientId, int FaxId, string RegistryNo, string Subject, DateTime AssignedAt);
}
