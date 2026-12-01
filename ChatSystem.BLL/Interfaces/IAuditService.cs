namespace ChatSystem.BLL.Interfaces
{
    public static class AuditActions
    {
        public const string DoctorApproved = "DoctorApproved";
        public const string DoctorRejected = "DoctorRejected";
        public const string UserBlocked = "UserBlocked";
        public const string UserUnblocked = "UserUnblocked";
        public const string UserDeleted = "UserDeleted";
        public const string UserRestored = "UserRestored";
        public const string DoctorCreatedByAdmin = "DoctorCreatedByAdmin";
        public const string DoctorUpdated = "DoctorUpdated";
        public const string LinkRemovedByAdmin = "LinkRemovedByAdmin";
        public const string CertificateDownloaded = "CertificateDownloaded";
    }

    public interface IAuditService
    {
        // Only adds the row to the DbContext: it is saved by the same SaveChanges as the action itself
        Task LogAsync(string action, string? targetUserId = null, string? entityType = null,
            string? entityId = null, string? reason = null, object? changes = null);

        // The action failed: pending audit rows must never be saved by a later SaveChanges
        void Discard();
    }
}
