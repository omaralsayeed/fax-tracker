using System;
using System.Collections.Generic;

namespace FaxTracker.Core.Models
{
    public sealed record Branch(int Id, string Name, string DbUsername, bool IsActive);

    public sealed record Soldier(
        int Id,
        int BranchId,
        string Name,
        string? Mobile,
        DateTime DischargeDate,
        bool IsDischarged);

    public sealed record Source(int Id, string Name);

    public sealed record Presentation(
        string? Presenter,
        DateTime ScheduledAt,
        string? Notes,
        DateTime? PresentedAt);

    public sealed record RecipientInput(
        int BranchId,
        int? SoldierId,
        DateTime? ReceivedAt);

    public sealed record FaxInput(
        string Subject,
        int SourceId,
        string? HeadEndorsement,
        string? DeputyEndorsement,
        IReadOnlyList<RecipientInput> Recipients,
        Presentation? Presentation);

    public sealed record FaxFilter(
        string? Text,
        DateTime? From,
        DateTime? To,
        IReadOnlyList<int>? BranchIds,
        IReadOnlyList<int>? SourceIds,
        bool? Delivered,
        bool? Seen,
        bool? HasPresentation);

    public enum FaxScope
    {
        Active,
        Archived,
        Trash
    }

    public sealed record Page<T>(IReadOnlyList<T> Items, int TotalCount);
}
