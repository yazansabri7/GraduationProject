using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Mapster;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ChatSystem.DAL.Transaction.Interface;
using ChatSystem.DAL.Repository.Interfaces;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Services
{
    public class AdminService : IAdminService
    {
        public const string DoctorNotFoundMessage = "Doctor not found.";
        public const string UserNotFoundMessage = "User not found.";
        public const string AdminNotAllowedMessage = "This action is not allowed on administrator accounts.";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IDoctorRepository _doctorRepository;
        private readonly INotificationService _notificationService;
        private readonly IEmailService _emailSender;
        private readonly IConfiguration _configuration;
        private readonly IForceLogoutSender _forceLogoutSender;
        private readonly IFileService _fileService;
        private readonly ILogger<AdminService> _logger;
        private readonly IAdminRepository _adminRepository;
        private readonly IDoctorPatientRepository _doctorPatientRepository;
        private readonly IDoctorPatientServices _doctorPatientServices;
        private readonly IMemoryCache _cache;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;

        public AdminService(UserManager<ApplicationUser> userManager
            , IDoctorRepository doctorRepository
            , INotificationService notificationService
            , IEmailService emailSender
            , IConfiguration configuration
            , IForceLogoutSender forceLogoutSender
            , IFileService fileService
            , ILogger<AdminService> logger
            , IAdminRepository adminRepository
            , IDoctorPatientRepository doctorPatientRepository
            , IDoctorPatientServices doctorPatientServices
            , IMemoryCache cache
            , IUnitOfWork unitOfWork
            , IAuditService auditService)
        {
            _auditService = auditService;
            _adminRepository = adminRepository;
            _doctorPatientRepository = doctorPatientRepository;
            _doctorPatientServices = doctorPatientServices;
            _cache = cache;
            _unitOfWork = unitOfWork;
            _userManager = userManager;
            _doctorRepository = doctorRepository;
            _notificationService = notificationService;
            _emailSender = emailSender;
            _configuration = configuration;
            _forceLogoutSender = forceLogoutSender;
            _fileService = fileService;
            _logger = logger;
        }

        public async Task<ApiResponce<List<DoctorApprovalResponse>>> GetDoctorsByStatusAsync(DoctorApprovalStatus status, HttpRequest request)
        {
            var doctors = await _doctorRepository.GetByApprovalStatusAsync(status);
            var reviewers = await _adminRepository.GetFullNamesAsync(doctors.Where(d => d.ReviewedByUserId != null).Select(d => d.ReviewedByUserId!));
            return new ApiResponce<List<DoctorApprovalResponse>>
            {
                Success = true,
                Message = "Doctors retrieved successfully",
                Data = doctors.Select(d => new DoctorApprovalResponse
                {
                    DoctorId = d.Id,
                    UserId = d.UserId,
                    FullName = d.User.FullName,
                    Email = d.User.Email,
                    PhoneNumber = d.User.PhoneNumber,
                    Specialization = d.Specialization,
                    ProfilePicture = ProfilePictureUrl.Build(request, d.User.ProfilePicture),
                    RegisteredAt = d.User.CreatedAt,
                    ApprovalStatus = d.ApprovalStatus.ToString(),
                    HasCertificate = _fileService.GetCertificatePath(d.Certificate) is not null,
                    ReviewedAt = d.ReviewedAt,
                    RejectionReason = d.RejectionReason,
                    ReviewedByName = d.ReviewedByUserId != null && reviewers.TryGetValue(d.ReviewedByUserId, out var reviewer) ? reviewer : null
                }).ToList()
            };
        }

        public async Task<ApiResponce<bool>> ApproveDoctorAsync(int doctorId, string adminUserId)
        {
            var doctor = await _doctorRepository.GetById(doctorId);
            if (doctor is null)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = DoctorNotFoundMessage };
            }
            if (doctor.ApprovalStatus == DoctorApprovalStatus.Approved)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = "Doctor is already approved." };
            }
            doctor.ApprovalStatus = DoctorApprovalStatus.Approved;
            doctor.ReviewedAt = DateTime.UtcNow;
            doctor.ReviewedByUserId = adminUserId;
            doctor.RejectionReason = null;
            await _auditService.LogAsync(AuditActions.DoctorApproved, doctor.UserId, "Doctor", doctor.Id.ToString());
            await _doctorRepository.Update(doctor);

            // Notification and email failures must not fail the request
            try
            {
                await _notificationService.CreateAsync(new CreateNotificationRequest
                {
                    UserId = doctor.UserId,
                    ActorUserId = adminUserId,
                    Type = NotificationType.DoctorApproved,
                    Title = "Account approved",
                    Message = "Your doctor account has been approved. Welcome to ChatSystem!",
                    ReferenceId = doctor.Id
                });
                var user = await _userManager.FindByIdAsync(doctor.UserId);
                if (user is not null)
                {
                    await SendUserEmailAsync(user, EmailTemplates.DoctorApproved(user.FullName, LoginUrl));
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Doctor {DoctorId} approved but the notification or email failed", doctorId);
            }
            return new ApiResponce<bool> { Success = true, Data = true, Message = "Doctor approved successfully" };
        }

        public async Task<ApiResponce<bool>> RejectDoctorAsync(int doctorId, string adminUserId, string reason)
        {
            reason = reason?.Trim() ?? string.Empty;
            if (reason.Length < 5 || reason.Length > 500)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = "Reason must be between 5 and 500 characters." };
            }
            var doctor = await _doctorRepository.GetById(doctorId);
            if (doctor is null)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = DoctorNotFoundMessage };
            }
            if (doctor.ApprovalStatus == DoctorApprovalStatus.Rejected)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = "Doctor is already rejected." };
            }
            doctor.ApprovalStatus = DoctorApprovalStatus.Rejected;
            doctor.ReviewedAt = DateTime.UtcNow;
            doctor.ReviewedByUserId = adminUserId;
            doctor.RejectionReason = reason;
            await _auditService.LogAsync(AuditActions.DoctorRejected, doctor.UserId, "Doctor", doctor.Id.ToString(), reason);
            await _doctorRepository.Update(doctor);

            // The rejected doctor must log in again, so the refresh token is cleared
            var user = await _userManager.FindByIdAsync(doctor.UserId);
            if (user is not null)
            {
                user.RefreshToken = null;
                user.RefreshTokenExpiration = null;
                await _userManager.UpdateAsync(user);
            }

            // Notification and email failures must not fail the request
            try
            {
                var message = $"Your registration was rejected: {reason}";
                await _notificationService.CreateAsync(new CreateNotificationRequest
                {
                    UserId = doctor.UserId,
                    ActorUserId = adminUserId,
                    Type = NotificationType.DoctorRejected,
                    Title = "Registration rejected",
                    Message = message.Length > 500 ? message[..500] : message,
                    ReferenceId = doctor.Id
                });
                if (user is not null)
                {
                    await SendUserEmailAsync(user, EmailTemplates.DoctorRejected(user.FullName, reason));
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Doctor {DoctorId} rejected but the notification or email failed", doctorId);
            }
            return new ApiResponce<bool> { Success = true, Data = true, Message = "Doctor rejected successfully" };
        }
        public async Task<ApiResponce<AdminStatsResponse>> GetStatsAsync()
        {
            var stats = await _adminRepository.GetStatsAsync();
            return new ApiResponce<AdminStatsResponse>
            {
                Success = true,
                Message = "Stats retrieved successfully",
                Data = stats.Adapt<AdminStatsResponse>()
            };
        }

        public async Task<ApiResponce<AdminUserPageResponse>> GetUsersAsync(string? role, string? search, string? status, int page, int pageSize, HttpRequest request)
        {
            status = string.IsNullOrWhiteSpace(status) ? "active" : status.Trim().ToLower();
            if (status != "active" && status != "blocked" && status != "deleted")
            {
                return new ApiResponce<AdminUserPageResponse> { Success = false, Message = "Status must be active, blocked or deleted." };
            }
            if (!string.IsNullOrWhiteSpace(role) && role != "Patient" && role != "Doctor" && role != "Admin")
            {
                return new ApiResponce<AdminUserPageResponse> { Success = false, Message = "Role must be Patient, Doctor or Admin." };
            }
            if (page < 1 || pageSize < 1 || pageSize > 100)
            {
                return new ApiResponce<AdminUserPageResponse> { Success = false, Message = "Page must be 1 or more and page size between 1 and 100." };
            }

            var (items, totalCount) = await _adminRepository.GetUsersAsync(role, search, status, page, pageSize);
            var responses = items.Select(i =>
            {
                var response = i.Adapt<AdminUserResponse>();
                response.ProfilePicture = ProfilePictureUrl.Build(request, i.ProfilePicture);
                return response;
            }).ToList();

            return new ApiResponce<AdminUserPageResponse>
            {
                Success = true,
                Message = "Users retrieved successfully",
                Data = new AdminUserPageResponse
                {
                    Items = responses,
                    TotalCount = totalCount,
                    Page = page,
                    PageSize = pageSize
                }
            };
        }

        public async Task<ApiResponce<AdminUserDetailsResponse>> GetUserDetailsAsync(string userId, HttpRequest request)
        {
            var details = await _adminRepository.GetUserDetailsAsync(userId);
            if (details is null)
            {
                return new ApiResponce<AdminUserDetailsResponse> { Success = false, Message = UserNotFoundMessage };
            }

            var response = details.Adapt<AdminUserDetailsResponse>();
            response.RecentAuditLogs = details.RecentAuditLogs.Select(ToAuditResponse).ToList();
            response.ProfilePicture = ProfilePictureUrl.Build(request, details.ProfilePicture);
            if (details.DoctorId is not null)
            {
                response.HasCertificate = _fileService.GetCertificatePath(details.Certificate) is not null;
            }
            if (details.PatientId is not null)
            {
                response.LatestAnalysis = details.LatestRiskLevel is null
                    ? null
                    : new AdminLatestAnalysisResponse
                    {
                        RiskLevel = details.LatestRiskLevel.Value.ToString(),
                        CreatedAt = details.LatestAnalysisAt!.Value
                    };
            }
            else
            {
                response.ActiveDoctors = null;
            }

            return new ApiResponce<AdminUserDetailsResponse>
            {
                Success = true,
                Message = "User retrieved successfully",
                Data = response
            };
        }

        public async Task<ApiResponce<AuditLogPageResponse>> GetAuditLogsAsync(string? action, string? actorUserId, string? targetUserId, string? search, DateTime? from, DateTime? to, int page, int pageSize)
        {
            if (page < 1 || pageSize < 1 || pageSize > 100)
            {
                return new ApiResponce<AuditLogPageResponse> { Success = false, Message = "Page must be 1 or more and page size between 1 and 100." };
            }
            var (items, totalCount) = await _adminRepository.GetAuditLogsAsync(action, actorUserId, targetUserId, search, from, to, page, pageSize);
            return new ApiResponce<AuditLogPageResponse>
            {
                Success = true,
                Message = "Audit logs retrieved successfully",
                Data = new AuditLogPageResponse
                {
                    Items = items.Select(ToAuditResponse).ToList(),
                    TotalCount = totalCount,
                    Page = page,
                    PageSize = pageSize
                }
            };
        }

        public async Task LogCertificateDownloadAsync(int doctorId)
        {
            var userId = await _doctorRepository.getUserIdByDoctorId(doctorId);
            await _auditService.LogAsync(AuditActions.CertificateDownloaded, userId, "Doctor", doctorId.ToString());
            await _unitOfWork.SaveChangesAsync();
        }

        // ChangesJson is returned as a JSON object, not a string
        private static AuditLogResponse ToAuditResponse(AuditLog log)
        {
            var response = log.Adapt<AuditLogResponse>();
            response.Changes = log.ChangesJson is null ? null : System.Text.Json.JsonDocument.Parse(log.ChangesJson).RootElement.Clone();
            return response;
        }

        // 404 for a missing user, 400 for administrator accounts (including the caller)
        private async Task<(ApplicationUser? User, ApiResponce<bool>? Error)> GetManageableUserAsync(string userId, string adminUserId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
            {
                return (null, new ApiResponce<bool> { Success = false, Data = false, Message = UserNotFoundMessage });
            }
            if (user.Id == adminUserId || await _userManager.IsInRoleAsync(user, "Admin"))
            {
                return (null, new ApiResponce<bool> { Success = false, Data = false, Message = AdminNotAllowedMessage });
            }
            return (user, null);
        }

        // Email failures never fail the action
        private async Task SendUserEmailAsync(ApplicationUser user, EmailContent email)
        {
            try
            {
                if (user.Email is not null)
                {
                    await _emailSender.SendEmailAsync(user.Email, email.Subject, email.Html, email.Text);
                    _logger.LogInformation("Email '{Subject}' sent to user {UserId}", email.Subject, user.Id);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Email '{Subject}' to user {UserId} failed", email.Subject, user.Id);
            }
        }

        // The "Log in" button is hidden when the frontend URL is empty
        private string? LoginUrl => _configuration["App:FrontendUrl"];

        // The user's open SignalR connections are closed (a failure never fails the action)
        private async Task ForceLogoutAsync(string userId, string reason)
        {
            try
            {
                await _forceLogoutSender.ForceLogoutAsync(userId, reason);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ForceLogout for user {UserId} failed", userId);
            }
        }

        // The user update failed after the audit row was added: the row is discarded, nothing is logged
        private ApiResponce<bool> UpdateFailed(IdentityResult result)
        {
            _auditService.Discard();
            return new ApiResponce<bool>
            {
                Success = false,
                Data = false,
                Message = "Failed to update the user.",
                Errors = result.Errors.Select(e => e.Description).ToList()
            };
        }

        private static string? ValidateReason(string? reason)
        {
            reason = reason?.Trim() ?? string.Empty;
            return reason.Length < 5 || reason.Length > 500 ? "Reason must be between 5 and 500 characters." : null;
        }

        public async Task<ApiResponce<bool>> BlockUserAsync(string userId, string adminUserId, string reason)
        {
            var (user, error) = await GetManageableUserAsync(userId, adminUserId);
            if (error is not null)
            {
                return error;
            }
            var reasonError = ValidateReason(reason);
            if (reasonError is not null)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = reasonError };
            }
            if (user!.IsBlocked)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = "User is already blocked." };
            }
            reason = reason.Trim();
            user.IsBlocked = true;
            user.BlockReason = reason;
            user.BlockedAt = DateTime.UtcNow;
            user.BlockedByUserId = adminUserId;
            user.RefreshToken = null;
            user.RefreshTokenExpiration = null;
            await _auditService.LogAsync(AuditActions.UserBlocked, user.Id, reason: reason);
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return UpdateFailed(updateResult);
            }
            await _userManager.UpdateSecurityStampAsync(user);
            _cache.Remove(UserStatusCache.Key(user.Id));

            await ForceLogoutAsync(user.Id, "blocked");
            await SendUserEmailAsync(user, EmailTemplates.AccountBlocked(user.FullName, reason));
            return new ApiResponce<bool> { Success = true, Data = true, Message = "User blocked successfully" };
        }

        public async Task<ApiResponce<bool>> UnblockUserAsync(string userId, string adminUserId)
        {
            var (user, error) = await GetManageableUserAsync(userId, adminUserId);
            if (error is not null)
            {
                return error;
            }
            if (!user!.IsBlocked)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = "User is not blocked." };
            }
            user.IsBlocked = false;
            user.BlockReason = null;
            user.BlockedAt = null;
            user.BlockedByUserId = null;
            await _auditService.LogAsync(AuditActions.UserUnblocked, user.Id);
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return UpdateFailed(updateResult);
            }
            _cache.Remove(UserStatusCache.Key(user.Id));

            await SendUserEmailAsync(user, EmailTemplates.AccountUnblocked(user.FullName, LoginUrl));
            return new ApiResponce<bool> { Success = true, Data = true, Message = "User unblocked successfully" };
        }

        public async Task<ApiResponce<bool>> DeleteUserAsync(string userId, string adminUserId, string reason)
        {
            var (user, error) = await GetManageableUserAsync(userId, adminUserId);
            if (error is not null)
            {
                return error;
            }
            var reasonError = ValidateReason(reason);
            if (reasonError is not null)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = reasonError };
            }
            if (user!.IsDeleted)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = "User is already deleted." };
            }
            reason = reason.Trim();
            // Soft delete: nothing is physically deleted, the medical records stay
            user.IsDeleted = true;
            user.DeleteReason = reason;
            user.DeletedAt = DateTime.UtcNow;
            user.DeletedByUserId = adminUserId;
            user.RefreshToken = null;
            user.RefreshTokenExpiration = null;
            await _auditService.LogAsync(AuditActions.UserDeleted, user.Id, reason: reason);
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return UpdateFailed(updateResult);
            }
            await _userManager.UpdateSecurityStampAsync(user);
            _cache.Remove(UserStatusCache.Key(user.Id));

            // End every active connection (counters stay correct and the other side is notified)
            var links = await _doctorPatientRepository.GetActiveLinksForUserAsync(user.Id);
            foreach (var link in links)
            {
                await _doctorPatientServices.UnlinkAsync(link.DoctorId, link.PatientId, adminUserId, UnlinkedBy.Admin);
            }

            await ForceLogoutAsync(user.Id, "deleted");
            await SendUserEmailAsync(user, EmailTemplates.AccountDeleted(user.FullName, reason));
            return new ApiResponce<bool> { Success = true, Data = true, Message = "User deleted successfully" };
        }

        public async Task<ApiResponce<bool>> RestoreUserAsync(string userId, string adminUserId)
        {
            var (user, error) = await GetManageableUserAsync(userId, adminUserId);
            if (error is not null)
            {
                return error;
            }
            if (!user!.IsDeleted)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = "User is not deleted." };
            }
            // The links are not restored automatically
            user.IsDeleted = false;
            user.DeleteReason = null;
            user.DeletedAt = null;
            user.DeletedByUserId = null;
            await _auditService.LogAsync(AuditActions.UserRestored, user.Id);
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return UpdateFailed(updateResult);
            }
            _cache.Remove(UserStatusCache.Key(user.Id));

            await SendUserEmailAsync(user, EmailTemplates.AccountRestored(user.FullName, LoginUrl));
            return new ApiResponce<bool> { Success = true, Data = true, Message = "User restored successfully" };
        }

        public async Task<ApiResponce<int>> AddDoctorAsync(AddDoctorRequest request, string adminUserId)
        {
            if (request.CertificateFile is not null)
            {
                var certificateError = _fileService.ValidateCertificate(request.CertificateFile);
                if (certificateError is not null)
                {
                    return new ApiResponce<int> { Success = false, Message = certificateError };
                }
            }
            if (await _userManager.FindByEmailAsync(request.Email) is not null)
            {
                return new ApiResponce<int> { Success = false, Message = "this Email is already exist" };
            }

            var user = new ApplicationUser()
            {
                UserName = request.UserName,
                Email = request.Email,
                FullName = request.FullName,
                PhoneNumber = request.PhoneNumber,
                City = request.City,
                DateOfBirth = request.DateOfBirth,
                Gender = request.Gender,
                EmailConfirmed = true
            };
            string? certificateFileName = null;
            Doctor? doctor = null;

            await _unitOfWork.BeginTransactionAsync();
            try
            {
                var result = await _userManager.CreateAsync(user, request.Password);
                if (!result.Succeeded)
                {
                    await _unitOfWork.RollbackAsync();
                    return new ApiResponce<int>
                    {
                        Success = false,
                        Message = "Failed to create user",
                        Errors = result.Errors.Select(e => e.Description).ToList()
                    };
                }
                await _userManager.AddToRoleAsync(user, "Doctor");
                if (request.CertificateFile is not null)
                {
                    certificateFileName = await _fileService.SaveCertificateAsync(request.CertificateFile);
                }
                doctor = new Doctor
                {
                    UserId = user.Id,
                    Specialization = request.Specialization,
                    Certificate = certificateFileName ?? string.Empty,
                    ApprovalStatus = DoctorApprovalStatus.Approved,
                    ReviewedAt = DateTime.UtcNow,
                    ReviewedByUserId = adminUserId
                };
                await _auditService.LogAsync(AuditActions.DoctorCreatedByAdmin, user.Id, "Doctor", null, null,
                    new { specialization = request.Specialization, certificateUploaded = certificateFileName is not null });
                await _doctorRepository.Create(doctor);
                await _unitOfWork.CommitAsync();
            }
            catch (Exception ex)
            {
                _auditService.Discard();
                await _unitOfWork.RollbackAsync();
                // No orphan files
                if (certificateFileName is not null)
                {
                    _fileService.DeleteCertificate(certificateFileName);
                }
                _logger.LogError(ex, "Failed to add doctor {Email}", request.Email);
                return new ApiResponce<int> { Success = false, Message = "Failed to add doctor" };
            }

            // The password is never sent
            await SendUserEmailAsync(user, EmailTemplates.AdminCreatedDoctor(user.FullName, LoginUrl));
            return new ApiResponce<int> { Success = true, Data = doctor.Id, Message = "Doctor created successfully" };
        }

        public async Task<ApiResponce<bool>> UpdateDoctorAsync(int doctorId, UpdateDoctorRequest request)
        {
            var doctor = await _doctorRepository.GetById(doctorId);
            if (doctor is null)
            {
                return new ApiResponce<bool> { Success = false, Data = false, Message = DoctorNotFoundMessage };
            }
            var changes = new Dictionary<string, object>();
            if (request.MaxPatients.HasValue)
            {
                if (request.MaxPatients < 1 || request.MaxPatients > 200)
                {
                    return new ApiResponce<bool> { Success = false, Data = false, Message = "Max patients must be between 1 and 200." };
                }
                if (request.MaxPatients < doctor.ActivePatientsCount)
                {
                    return new ApiResponce<bool>
                    {
                        Success = false,
                        Data = false,
                        Message = $"Max patients cannot be lower than the current number of active patients ({doctor.ActivePatientsCount})."
                    };
                }
                if (doctor.MaxPatients != request.MaxPatients.Value)
                {
                    changes["maxPatients"] = new { old = doctor.MaxPatients, @new = request.MaxPatients.Value };
                }
                doctor.MaxPatients = request.MaxPatients.Value;
            }
            if (request.Specialization is not null)
            {
                if (string.IsNullOrWhiteSpace(request.Specialization))
                {
                    return new ApiResponce<bool> { Success = false, Data = false, Message = "Specialization cannot be empty." };
                }
                if (doctor.Specialization != request.Specialization.Trim())
                {
                    changes["specialization"] = new { old = doctor.Specialization, @new = request.Specialization.Trim() };
                }
                doctor.Specialization = request.Specialization.Trim();
            }
            if (request.IsAvailable.HasValue)
            {
                if (doctor.IsAvailable != request.IsAvailable.Value)
                {
                    changes["isAvailable"] = new { old = doctor.IsAvailable, @new = request.IsAvailable.Value };
                }
                doctor.IsAvailable = request.IsAvailable.Value;
            }
            if (changes.Count > 0)
            {
                await _auditService.LogAsync(AuditActions.DoctorUpdated, doctor.UserId, "Doctor", doctor.Id.ToString(), null, changes);
            }
            await _doctorRepository.Update(doctor);
            return new ApiResponce<bool> { Success = true, Data = true, Message = "Doctor updated successfully" };
        }

        public async Task<ApiResponce<AdminProfileResponse>> GetAdminProfileAsync(string userId , HttpRequest request)
        {
            var admin = await _userManager.FindByIdAsync(userId);
            if(admin is null || !await _userManager.IsInRoleAsync(admin, "Admin"))
            {
                return new ApiResponce<AdminProfileResponse>
                {
                    Message = "Admin not found",
                    Data = null
                };
            }
            var response = admin.BuildAdapter()
               .AddParameters("Scheme", request.Scheme)
               .AddParameters("Host", request.Host)
               .AdaptToType<AdminProfileResponse>();
            return new ApiResponce<AdminProfileResponse>
            {
                Success = true,
                Message = "Admin profile retrieved successfully",
                Data = response
            };
        }


        public async Task<ApiResponce<bool>> UpdateAdminProfileAsync( string userId,UpdateAdminProfileRequest request)
        {
            var admin = await _userManager.FindByIdAsync(userId);

            if (admin is null || !await _userManager.IsInRoleAsync(admin, "Admin"))
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Data = false,
                    Message = "Admin not found"
                };
            }

            // Update ApplicationUser properties
            if (request.FullName != null)
                admin.FullName = request.FullName.Trim();

            if (request.PhoneNumber != null)
                admin.PhoneNumber = request.PhoneNumber.Trim();

            if (request.City != null)
                admin.City = request.City.Trim();

            var result = await _userManager.UpdateAsync(admin);

            if (!result.Succeeded)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Data = false,
                    Message = "Failed to update admin profile",
                    Errors = result.Errors.Select(e => e.Description).ToList()
                };
            }

            return new ApiResponce<bool>
            {
                Success = true,
                Data = true,
                Message = "Admin profile updated successfully"
            };
        }

    }
}
