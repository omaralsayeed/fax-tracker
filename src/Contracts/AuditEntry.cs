using System;

namespace FaxTracker.Core.Models
{
    public enum AuditAction
    {
        Login,
        FaxAdd,
        FaxEdit,
        FaxArchive,
        FaxRestore,
        FaxDelete,
        FaxPurge,
        AttachmentAdd,
        AttachmentRemove,
        Download,
        Print,
        Export,
        Delivery,
        FirstView,
        Presented,
        SettingsChange,
        Backup,
        Restore,
        Discharge
    }

    public sealed record AuditEntry(
        long Id,
        DateTime At,
        string Actor,
        string MachineName,
        AuditAction Action,
        string Entity,
        int? EntityId,
        string? Details);
}
