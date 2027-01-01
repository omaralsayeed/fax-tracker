using System;
using System.Collections.Generic;
using FaxTracker.Core.Models;

namespace FaxTracker.Contracts
{
    public static class UserRoles
    {
        public const string Admin = "admin";
        public const string Branch = "branch";
    }

    public sealed record ApiErrorResponse(string Code, string Message);

    public sealed record HealthResponse(string Status, int SchemaVersion, DateTime ServerTime);

    public sealed record ServerNowResponse(DateTime Now);
    public sealed record NextRegistryResponse(string RegistryNo);

    public sealed record LoginRequest(string Username, string Password, string? MachineName = null);

    public sealed record LoginResponse(
        string Token,
        DateTime ExpiresAt,
        string Username,
        string Role,
        int SchemaVersion,
        Branch? Branch);

    public sealed record MeResponse(
        string Username,
        string Role,
        int SchemaVersion,
        Branch? Branch);

    public sealed record IdResponse(int Id);

    public sealed record CountResponse(int Count);

    public sealed record CreateFaxRequest(FaxInput Input, IReadOnlyList<PreparedFile>? Attachments = null);

    public sealed record UpdateFaxRequest(
        FaxInput Input,
        IReadOnlyList<PreparedFile>? Added = null,
        IReadOnlyList<int>? Removed = null);

    public sealed record BulkIdsRequest(IReadOnlyList<int> Ids);

    public sealed record SetArchivedRequest(IReadOnlyList<int> Ids, bool Archived);

    public sealed record DeliverRequest(int BranchId, int SoldierId, DateTime? ReceivedAt);

    public sealed record BulkDeliverRequest(IReadOnlyList<int> FaxIds, int BranchId, int SoldierId, DateTime? ReceivedAt);

    public sealed record LogFaxActionRequest(AuditAction Action, string? DetailsJson = null);

    public sealed record CreateBranchRequest(string Name, string Username, string Password);

    public sealed record SetBranchActiveRequest(bool IsActive);

    public sealed record UpdateBranchRequest(string Name, string? NewPassword = null);

    public sealed record ResetPasswordRequest(string Password);

    public sealed record SoldierCountsResponse(Dictionary<int, int> Counts);

    public sealed record CreateSoldierRequest(int BranchId, string Name, string? Mobile, DateTime DischargeDate);

    public sealed record UpdateSoldierRequest(int Id, int BranchId, string Name, string? Mobile, DateTime DischargeDate);

    public sealed record CreateSourceRequest(string Name);

    public sealed record RenameSourceRequest(string Name);

    public sealed record SetSettingRequest(byte[] Value);

    public sealed record ReminderMinutesRequest(int Minutes);

    public sealed record ReminderMinutesResponse(int Minutes);
}
