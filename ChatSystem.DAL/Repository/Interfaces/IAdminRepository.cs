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
    }
}
