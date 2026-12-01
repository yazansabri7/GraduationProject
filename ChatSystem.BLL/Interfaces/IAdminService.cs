using ChatSystem.DAL.Models;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Interfaces
{
    public interface IAdminService
    {
        Task<ApiResponce<AdminProfileResponse>> GetAdminProfileAsync(string userId , HttpRequest request);
        Task<ApiResponce<bool>> UpdateAdminProfileAsync(string userId, UpdateAdminProfileRequest request);
        Task<ApiResponce<List<DoctorApprovalResponse>>> GetDoctorsByStatusAsync(DoctorApprovalStatus status, HttpRequest request);
        Task<ApiResponce<bool>> ApproveDoctorAsync(int doctorId, string adminUserId);
        Task<ApiResponce<bool>> RejectDoctorAsync(int doctorId, string adminUserId, string reason);
        Task<ApiResponce<AdminStatsResponse>> GetStatsAsync();
        Task<ApiResponce<AdminUserPageResponse>> GetUsersAsync(string? role, string? search, string? status, int page, int pageSize, HttpRequest request);
        Task<ApiResponce<AdminUserDetailsResponse>> GetUserDetailsAsync(string userId, HttpRequest request);
        Task<ApiResponce<bool>> BlockUserAsync(string userId, string adminUserId, string reason);
        Task<ApiResponce<bool>> UnblockUserAsync(string userId, string adminUserId);
        Task<ApiResponce<bool>> DeleteUserAsync(string userId, string adminUserId, string reason);
        Task<ApiResponce<bool>> RestoreUserAsync(string userId, string adminUserId);
        Task<ApiResponce<int>> AddDoctorAsync(AddDoctorRequest request, string adminUserId);
        Task<ApiResponce<bool>> UpdateDoctorAsync(int doctorId, UpdateDoctorRequest request);
        Task<ApiResponce<AuditLogPageResponse>> GetAuditLogsAsync(string? action, string? actorUserId, string? targetUserId, string? search, DateTime? from, DateTime? to, int page, int pageSize);
        Task LogCertificateDownloadAsync(int doctorId);
    }
}
