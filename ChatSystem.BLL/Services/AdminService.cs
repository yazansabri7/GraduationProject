using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Mapster;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Logging;
using ChatSystem.DAL.Repository.Interfaces;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Services
{
    public class AdminService : IAdminService
    {
        public const string DoctorNotFoundMessage = "Doctor not found.";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IDoctorRepository _doctorRepository;
        private readonly INotificationService _notificationService;
        private readonly IEmailSender _emailSender;
        private readonly IFileService _fileService;
        private readonly ILogger<AdminService> _logger;

        public AdminService(UserManager<ApplicationUser> userManager
            , IDoctorRepository doctorRepository
            , INotificationService notificationService
            , IEmailSender emailSender
            , IFileService fileService
            , ILogger<AdminService> logger)
        {
            _userManager = userManager;
            _doctorRepository = doctorRepository;
            _notificationService = notificationService;
            _emailSender = emailSender;
            _fileService = fileService;
            _logger = logger;
        }

        public async Task<ApiResponce<List<DoctorApprovalResponse>>> GetDoctorsByStatusAsync(DoctorApprovalStatus status, HttpRequest request)
        {
            var doctors = await _doctorRepository.GetByApprovalStatusAsync(status);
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
                    RejectionReason = d.RejectionReason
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
                if (user?.Email is not null)
                {
                    await _emailSender.SendEmailAsync(user.Email, "Account approved",
                        "<p>Your ChatSystem doctor account has been approved. You can now log in.</p>");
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
                if (user?.Email is not null)
                {
                    await _emailSender.SendEmailAsync(user.Email, "Registration rejected",
                        $"<p>Your ChatSystem doctor registration was rejected. Reason: {System.Net.WebUtility.HtmlEncode(reason)}. You can upload a new certificate.</p>");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Doctor {DoctorId} rejected but the notification or email failed", doctorId);
            }
            return new ApiResponce<bool> { Success = true, Data = true, Message = "Doctor rejected successfully" };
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
