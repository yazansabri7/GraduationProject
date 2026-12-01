using ChatSystem.DAL.Models;
using ChatSystem.DAL.QueryModels;

namespace ChatSystem.DAL.Repository.Interfaces
{
    public interface IAdminRepository
    {
        Task<AdminStatsQueryModel> GetStatsAsync();

        // status: active | blocked | deleted
        Task<(List<AdminUserQueryModel> Items, int TotalCount)> GetUsersAsync(
            string? role, string? search, string status, int page, int pageSize);

        Task<AdminUserDetailsQueryModel?> GetUserDetailsAsync(string userId);

        // Only adds to the DbContext (saved together with the action itself)
        void AddAuditLog(AuditLog log);

        // Detaches the audit rows that were added but not saved (the action failed)
        void DiscardPendingAuditLogs();

        Task<(List<AuditLog> Items, int TotalCount)> GetAuditLogsAsync(
            string? action, string? actorUserId, string? targetUserId, string? search,
            DateTime? from, DateTime? to, int page, int pageSize);

        // Full name of each reviewer, by user id
        Task<Dictionary<string, string>> GetFullNamesAsync(IEnumerable<string> userIds);
    }
}
