using Azure.Core;
using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DAL.Transaction.Interface;
using ChatSystem.DTO;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace ChatSystem.BLL.Services
{
    public class AuthService : IAuthService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IJwtService _jwtService;
        private readonly IDoctorRepository _doctorRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IEmailService _emailSender;
        private readonly IPatientRepository _patientRepository;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IFileService _fileService;
        private readonly INotificationService _notificationService;
        private readonly ILogger<AuthService> _logger;

        private const int ResetCodeExpirationMinutes = 10;
        private const string ResetCodeSentMessage = "If an account with this email exists, we sent a reset code.";
        private const int ResetCodeResendSeconds = 60;
        private const int ConfirmationEmailResendSeconds = 60;
        private const int MaxResetCodesPerWindow = 5;
        private const int ResetCodeWindowMinutes = 60;
        private const int MaxResetPasswordAttempts = 5;

        public AuthService(UserManager<ApplicationUser> userManager
            , IJwtService jwtService, IDoctorRepository doctorRepository
            , IUnitOfWork unitOfWork
            ,IEmailService emailSender
            ,IPatientRepository patientRepository
            ,SignInManager<ApplicationUser> signInManager
            ,IFileService fileService
            ,INotificationService notificationService
            ,ILogger<AuthService> logger)
        {
            _notificationService = notificationService;
            _logger = logger;
            _jwtService = jwtService;
            _userManager = userManager;
            _doctorRepository = doctorRepository;
            _unitOfWork = unitOfWork;
            _emailSender = emailSender;
            _patientRepository = patientRepository;
            _signInManager = signInManager;
            _fileService = fileService;
        }
        public async Task<LoginResponse> Login(LoginRequest loginDto)
        {
            try
            {
                var user = await _userManager.FindByEmailAsync(loginDto.Email);
                if (user is null || user.IsDeleted)
                {
                    return new LoginResponse
                    {
                        Success = false,
                        Message = "Invalid email or password"
                    };
                }
                if(await _userManager.IsLockedOutAsync(user))
                {
                    return new LoginResponse
                    {
                        Success = false,
                        Message = "Account is locked out , please try again later"
                    };
                }
                var result = await _signInManager.CheckPasswordSignInAsync(user, loginDto.Password, true);

                if(result.IsLockedOut)
                {
                    return new LoginResponse
                    {
                        Success = false,
                        Message = "Account is locked duo to multiple failed login attempts"
                    };
                }
                else if(result.IsNotAllowed)
                {
                    return new LoginResponse
                    {
                        Success = false,
                        Message = "Please confirm your email first. You can request a new confirmation link."
                    };
                }
                if (!result.Succeeded)
                {
                    return new LoginResponse
                    {
                        Success = false,
                        Message = "Invalid email or password",
                        Errors = new List<string>() {result.ToString() }
                    };
                }
                if (user.IsBlocked)
                {
                    return new LoginResponse
                    {
                        Success = false,
                        Message = $"Your account has been blocked: {user.BlockReason}"
                    };
                }
                var approvalError = await GetDoctorApprovalErrorAsync(user);
                if (approvalError is not null)
                {
                    return new LoginResponse
                    {
                        Success = false,
                        Message = approvalError
                    };
                }
                var token = await _jwtService.GenerateTokenAsync(user);
                var refreshToken = _jwtService.GenerateRefreshToken();
                user.RefreshToken = refreshToken;
                user.RefreshTokenExpiration = DateTime.UtcNow.AddDays(7);
                await _userManager.UpdateAsync(user);
                return new LoginResponse
                {
                    Success = true,
                    Message = "Login successful",
                    Token = token,
                    RefreshToken = refreshToken
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Login failed for {Email}", loginDto.Email);
                return new LoginResponse
                {
                    Success = false,
                    Message = "Login failed"
                };
            }
        }

        public async Task<RegisterResponse> RegisterDoctor(RegisterDoctorRequest registerDto , HttpRequest request)
        {
            // Validate the certificate file first, before creating anything
            var certificateError = _fileService.ValidateCertificate(registerDto.CertificateFile);
            if (certificateError is not null)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = certificateError
                };
            }
            if (registerDto.Password != registerDto.ConfirmPassword) {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Password and Confirm Password do not match"
                };
            } 

            var ExistingEmail = await _userManager.FindByEmailAsync(registerDto.Email);
            if (ExistingEmail is not null) {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "this Email is already exist"
                };
            }
            string? certificateFileName = null;
            Doctor? doctor = null;
            var user=new ApplicationUser()
            {
                UserName = registerDto.UserName,
                Email = registerDto.Email,
                FullName = registerDto.FullName,
                PhoneNumber = registerDto.PhoneNumber,
                City = registerDto.City,
                DateOfBirth = registerDto.DateOfBirth,
                Gender = registerDto.Gender,
                
            };
                await _unitOfWork.BeginTransactionAsync();
            try
            {
                var result = await _userManager.CreateAsync(user, registerDto.Password);
                if (!result.Succeeded)
                {
                    await _unitOfWork.RollbackAsync();
                    return new RegisterResponse
                    {
                        Success = false,
                        Message = "Failed to create user",
                        Errors = result.Errors.Select(e => e.Description).ToList()
                    };
                }
                var roleResult = await _userManager.AddToRoleAsync(user, "Doctor");
                if (!roleResult.Succeeded)
                {
                    await _unitOfWork.RollbackAsync();
                    return new RegisterResponse
                    {
                        Success = false,
                        Message = "Failed to assign the doctor role",
                        Errors = roleResult.Errors.Select(e => e.Description).ToList()
                    };
                }

                certificateFileName = await _fileService.SaveCertificateAsync(registerDto.CertificateFile!);
                doctor = new Doctor
                {
                    UserId = user.Id,
                    Specialization = registerDto.Specialization,
                    Certificate = certificateFileName,
                    ApprovalStatus = DoctorApprovalStatus.Pending
                };
                await _doctorRepository.Create(doctor);

                await _unitOfWork.CommitAsync();

            }
            catch(Exception ex)
            {
                await _unitOfWork.RollbackAsync();
                // No orphan files: remove the saved certificate if the registration failed
                if (certificateFileName is not null)
                    _fileService.DeleteCertificate(certificateFileName);
                _logger.LogError(ex, "Failed to register doctor {Email}", registerDto.Email);
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Failed to register doctor"
                };
            }
            // The account is committed: an email failure can no longer fail the registration (ResendConfirmationEmail exists)
            _logger.LogInformation("Doctor {UserId} registered and committed", user.Id);
            await SendConfirmationEmailAsync(user, request, isDoctor: true);
            return new RegisterResponse
            {
                Success = true,
                Message = "Doctor registered successfully. Your account will be activated after an admin reviews your certificate."
            };

        }

        public async Task<RegisterResponse> RegisterPatient(RegisterPatientRequest registerPatientDto ,HttpRequest request)
        {
            if (registerPatientDto.Password != registerPatientDto.ConfirmPassword)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Password and Confirm Password do not match"
                };
            }
            var existingEmail = await _userManager.FindByEmailAsync(registerPatientDto.Email);
            if (existingEmail is not null)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "this Email is already exist"
                };
            }
            var user = new ApplicationUser()
            {
                UserName = registerPatientDto.UserName,
                Email = registerPatientDto.Email,
                FullName = registerPatientDto.FullName,
                DateOfBirth = registerPatientDto.DateOfBirth,
                Gender = registerPatientDto.Gender,
                City = registerPatientDto.City,
                PhoneNumber = registerPatientDto.PhoneNumber
            };
            try
            {
                await _unitOfWork.BeginTransactionAsync();
                var result = await _userManager.CreateAsync(user, registerPatientDto.Password);
                if (!result.Succeeded)
                {
                    await _unitOfWork.RollbackAsync();
                    return new RegisterResponse
                    {
                        Success = false,
                        Message = "Failed to create user",
                        Errors = result.Errors.Select(e => e.Description).ToList()
                    };
                }
                var roleResult = await _userManager.AddToRoleAsync(user, "Patient");
                if (!roleResult.Succeeded)
                {
                    await _unitOfWork.RollbackAsync();
                    return new RegisterResponse
                    {
                        Success = false,
                        Message = "Failed to assign the patient role",
                        Errors = roleResult.Errors.Select(e => e.Description).ToList()
                    };
                }
                var patient = new Patient
                {
                    UserId = user.Id,
                    Age = registerPatientDto.Age,
                    Height = registerPatientDto.Height,
                    Weight = registerPatientDto.Weight
                };
                await _patientRepository.Create(patient);
                await _unitOfWork.CommitAsync();
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync();
                _logger.LogError(ex, "Failed to register patient {Email}", registerPatientDto.Email);
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Failed to register patient"
                };
            }
            // The account is committed: an email failure can no longer fail the registration (ResendConfirmationEmail exists)
            _logger.LogInformation("Patient {UserId} registered and committed", user.Id);
            await SendConfirmationEmailAsync(user, request, isDoctor: false);
            return new RegisterResponse
            {
                Success = true,
                Message = "Patient registered successfully"
            };
        }

        public async Task<bool> ConfirmEmailAsync(string token , string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is  null) {
                return false;
            }

            // The same link can be opened twice (Identity accepts the token again): notify only the first time
            var wasAlreadyConfirmed = user.EmailConfirmed;

            var result = await _userManager.ConfirmEmailAsync(user,token);
            if(!result.Succeeded)
            {
                return false;
            }

            // A doctor with a confirmed email is now worth the admins' attention (never fails the confirmation)
            try
            {
                if (!wasAlreadyConfirmed && await _userManager.IsInRoleAsync(user, "Doctor"))
                {
                    var doctor = await _doctorRepository.GetByUserIdAsync(user.Id);
                    if (doctor is not null && doctor.ApprovalStatus == DoctorApprovalStatus.Pending)
                    {
                        await NotifyAdminsAsync(
                            user.Id,
                            "New doctor registration",
                            $"Dr. {user.FullName} ({doctor.Specialization}) is waiting for approval.",
                            doctor.Id);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to notify the admins after user {UserId} confirmed the email", user.Id);
            }

            return true;
        }
        public async Task<ForgetPasswordResponse> ForgetPasswordAsync(ForgetPasswordRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user is null || user.IsDeleted || user.IsBlocked)
            {
                return new ForgetPasswordResponse
                {
                    Success = true,
                    Message = ResetCodeSentMessage
                };
            }
            var now = DateTime.UtcNow;
            // Kept so a failed email can be undone (the user is not throttled for an email that never arrived)
            var previousCode = user.CodeResetPassword;
            var previousExpiration = user.CodeResetPasswordExpiration;
            var previousAttempts = user.ResetPasswordAttempts;
            var previousLastSentAt = user.ResetCodeLastSentAt;
            var previousSentInWindow = user.ResetCodesSentInWindow;
            var previousWindowStart = user.ResetCodeWindowStart;
            if (user.ResetCodeLastSentAt.HasValue &&
                now - user.ResetCodeLastSentAt.Value < TimeSpan.FromSeconds(ResetCodeResendSeconds))
            {
                return new ForgetPasswordResponse
                {
                    Success = false,
                    Message = "Please wait a minute before requesting a new code."
                };
            }
            // Hourly limit: start a new window when there is none or it is older than 1 hour
            if (!user.ResetCodeWindowStart.HasValue ||
                now - user.ResetCodeWindowStart.Value > TimeSpan.FromMinutes(ResetCodeWindowMinutes))
            {
                user.ResetCodeWindowStart = now;
                user.ResetCodesSentInWindow = 0;
            }
            if (user.ResetCodesSentInWindow >= MaxResetCodesPerWindow)
            {
                return new ForgetPasswordResponse
                {
                    Success = false,
                    Message = "Too many code requests. Please try again later."
                };
            }
            var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            user.CodeResetPassword = code;
            user.CodeResetPasswordExpiration = now.AddMinutes(ResetCodeExpirationMinutes);
            user.ResetPasswordAttempts = 0;
            user.ResetCodeLastSentAt = now;
            user.ResetCodesSentInWindow++;
            if (!await SendEmailAsync(user, EmailTemplates.PasswordResetCode(user.FullName, code, ResetCodeExpirationMinutes)))
            {
                user.CodeResetPassword = previousCode;
                user.CodeResetPasswordExpiration = previousExpiration;
                user.ResetPasswordAttempts = previousAttempts;
                user.ResetCodeLastSentAt = previousLastSentAt;
                user.ResetCodesSentInWindow = previousSentInWindow;
                user.ResetCodeWindowStart = previousWindowStart;
                return new ForgetPasswordResponse
                {
                    Success = false,
                    Message = "We couldn't send the email right now. Please try again in a few minutes."
                };
            }
            await _userManager.UpdateAsync(user);
            return new ForgetPasswordResponse
            {
                Success = true,
                Message = ResetCodeSentMessage
            };
        }
        public async Task<ResetPasswordResponse> ResetPasswordAsync(ResetPasswordRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user is null || user.IsDeleted || user.IsBlocked)
            {
                return new ResetPasswordResponse
                {
                    Success = false,
                    Message = "Invalid or expired code. Please request a new code."
                };
            }
            else if (string.IsNullOrEmpty(user.CodeResetPassword) ||
                user.CodeResetPasswordExpiration == null ||
                user.CodeResetPasswordExpiration < DateTime.UtcNow)
            {
                return new ResetPasswordResponse
                {
                    Success = false,
                    Message = "Invalid or expired code. Please request a new code."
                };
            }
            else if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(user.CodeResetPassword),
                Encoding.UTF8.GetBytes(request.Code ?? string.Empty)))
            {
                user.ResetPasswordAttempts++;
                if (user.ResetPasswordAttempts >= MaxResetPasswordAttempts)
                {
                    user.CodeResetPassword = null;
                    user.CodeResetPasswordExpiration = null;
                    await _userManager.UpdateAsync(user);
                    return new ResetPasswordResponse
                    {
                        Success = false,
                        Message = "Too many attempts. Please request a new code."
                    };
                }
                await _userManager.UpdateAsync(user);
                return new ResetPasswordResponse
                {
                    Success = false,
                    Message = MaxResetPasswordAttempts - user.ResetPasswordAttempts == 1
                        ? "Invalid code. 1 attempt left."
                        : $"Invalid code. {MaxResetPasswordAttempts - user.ResetPasswordAttempts} attempts left."
                };
            }
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, request.NewPassword);
            if (!result.Succeeded)
            {
                return new ResetPasswordResponse
                {
                    Success = false,
                    Message = "Failed to reset password",
                    Errors = result.Errors.Select(e => e.Description).ToList()
                };
            }
            user.CodeResetPassword = null;
            user.CodeResetPasswordExpiration = null;
            user.ResetPasswordAttempts = 0;
            user.ResetCodesSentInWindow = 0;
            user.ResetCodeWindowStart = null;
            user.RefreshToken = null;
            user.RefreshTokenExpiration = null;
            await _userManager.UpdateAsync(user);
            await _userManager.UpdateSecurityStampAsync(user);
            await SendEmailAsync(user, EmailTemplates.PasswordChanged(user.FullName));
            return new ResetPasswordResponse
            {
                Success = true,
                Message = "Password reset successfully"
            };
        }


        public async Task<ApiResponce<bool>> UploadProfilePictureAsync(IFormFile? file, string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);

            if (user is null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "User not found"
                };
            }

            // Validate before saving anything: images only + size limit
            var fileError = await _fileService.ValidateProfilePictureAsync(file);
            if (fileError is not null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = fileError
                };
            }

            // Save the old picture name
            var oldPicture = user.ProfilePicture;

            string? newPicture = null;

            try
            {
                // Upload new picture first
                newPicture = await _fileService.UploadAsync(
                    file!, "ProfilePictures");

                if (string.IsNullOrEmpty(newPicture))
                {
                    return new ApiResponce<bool>
                    {
                        Success = false,
                        Message = "Failed to upload picture"
                    };
                }

                // Update database
                user.ProfilePicture = newPicture;

                var result = await _userManager.UpdateAsync(user);

                if (!result.Succeeded)
                {
                    user.ProfilePicture = oldPicture;

                    await _fileService.DeleteAsync(
                        "ProfilePictures", newPicture);

                    return new ApiResponce<bool>
                    {
                        Success = false,
                        Message = "Failed to save profile picture",
                        Errors = result.Errors.Select(e => e.Description).ToList()
                    };
                }

                // Delete old picture after successful update
                if (!string.IsNullOrEmpty(oldPicture))
                {
                    
                        await _fileService.DeleteAsync(
                            "ProfilePictures", oldPicture);
                   
                }

                return new ApiResponce<bool>
                {
                    Success = true,
                    Message = "Profile picture updated successfully",
                    Data = true
                };
            }
            
            catch (Exception)
            {
              // cleanup of the new file
                if (!string.IsNullOrEmpty(newPicture))
                {
                  
                        await _fileService.DeleteAsync(
                            "ProfilePictures", newPicture);
                  
                }

                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Failed to update profile picture",
                    Data = false
                };
            }
        }


        public async Task<ApiResponce<bool>> DeleteProfilePictureAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "User not found"
                };
            }
            if (string.IsNullOrEmpty(user.ProfilePicture))
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "No profile picture to delete"
                };
            }
            await _fileService.DeleteAsync("ProfilePictures", user.ProfilePicture);
            user.ProfilePicture = null;
            await _userManager.UpdateAsync(user);
            return new ApiResponce<bool>
            {
                Success = true,
                Message = "Profile picture deleted successfully"
            };
        }
        // Token + email + throttle timestamp; returns whether the email was sent (never throws)
        private async Task<bool> SendConfirmationEmailAsync(ApplicationUser user, HttpRequest request, bool isDoctor)
        {
            try
            {
                var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                token = Uri.EscapeDataString(token);
                var emailUrl = $"{request.Scheme}://{request.Host}/api/Account/ConfirmEmail?&token={token}&userId={user.Id}";
                var email = isDoctor
                    ? EmailTemplates.DoctorRegistered(user.FullName, emailUrl)
                    : EmailTemplates.PatientWelcome(user.FullName, emailUrl);
                if (!await SendEmailAsync(user, email))
                {
                    return false;
                }
                user.ConfirmationEmailLastSentAt = DateTime.UtcNow;
                await _userManager.UpdateAsync(user);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Confirmation email for user {UserId} failed", user.Id);
                return false;
            }
        }

        public async Task<RegisterResponse> ResendConfirmationEmailAsync(ResendConfirmationEmailRequest request, HttpRequest httpRequest)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);
            // The same answer for unknown, blocked and deleted accounts, so it does not reveal whether an account exists
            if (user is null || user.IsDeleted || user.IsBlocked)
            {
                return new RegisterResponse
                {
                    Success = true,
                    Message = "If an account with this email exists and is not confirmed, we sent a new confirmation link."
                };
            }
            if (user.EmailConfirmed)
            {
                return new RegisterResponse
                {
                    Success = true,
                    Message = "Your email is already confirmed. You can log in."
                };
            }
            if (user.ConfirmationEmailLastSentAt.HasValue &&
                DateTime.UtcNow - user.ConfirmationEmailLastSentAt.Value < TimeSpan.FromSeconds(ConfirmationEmailResendSeconds))
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Please wait a minute before requesting a new confirmation email."
                };
            }

            if (!await SendConfirmationEmailAsync(user, httpRequest, await _userManager.IsInRoleAsync(user, "Doctor")))
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "We couldn't send the email right now. Please try again in a few minutes."
                };
            }
            return new RegisterResponse
            {
                Success = true,
                Message = "If an account with this email exists and is not confirmed, we sent a new confirmation link."
            };
        }

        // Doctors can only log in when an admin approved them (null = allowed)
        private async Task<string?> GetDoctorApprovalErrorAsync(ApplicationUser user)
        {
            if (!await _userManager.IsInRoleAsync(user, "Doctor"))
            {
                return null;
            }
            var doctor = await _doctorRepository.GetByUserIdAsync(user.Id);
            if (doctor is null)
            {
                return null;
            }
            return doctor.ApprovalStatus switch
            {
                DoctorApprovalStatus.Pending => "Your account is pending admin approval.",
                DoctorApprovalStatus.Rejected => $"Your registration was rejected: {doctor.RejectionReason}. You can upload a new certificate.",
                _ => null
            };
        }

        // An email failure never fails the action
        private async Task<bool> SendEmailAsync(ApplicationUser user, EmailContent email)
        {
            try
            {
                if (user.Email is not null)
                {
                    await _emailSender.SendEmailAsync(user.Email, email.Subject, email.Html, email.Text);
                    _logger.LogInformation("Email '{Subject}' sent to user {UserId}", email.Subject, user.Id);
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Email '{Subject}' to user {UserId} failed", email.Subject, user.Id);
            }
            return false;
        }

        // Persisted + real-time notification for every admin (never fails the caller)
        private async Task NotifyAdminsAsync(string actorUserId, string title, string message, int doctorId)
        {
            try
            {
                var admins = await _userManager.GetUsersInRoleAsync("Admin");
                if (admins.Count == 0)
                {
                    return;
                }

                // Track every notification, save once, and only then send them in real time
                var notifications = new List<Notification>();
                foreach (var admin in admins)
                {
                    notifications.Add(await _notificationService.PrepareAsync(new CreateNotificationRequest
                    {
                        UserId = admin.Id,
                        ActorUserId = actorUserId,
                        Type = NotificationType.DoctorRegistered,
                        Title = title,
                        Message = message,
                        ReferenceId = doctorId
                    }));
                }
                await _unitOfWork.SaveChangesAsync();

                await Task.WhenAll(
                    notifications.Select(async notification =>
                    {
                        try
                        {
                            await _notificationService.SendAsync(notification);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex,
                                "Notification {NotificationId} saved but SignalR delivery failed.",
                                notification.Id);
                        }
                    })
                );
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to notify admins about doctor {DoctorId}", doctorId);
            }
        }

        public async Task<RegisterResponse> ResubmitDoctorCertificateAsync(ResubmitDoctorCertificateRequest request)
        {
            var certificateError = _fileService.ValidateCertificate(request.CertificateFile);
            if (certificateError is not null)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = certificateError
                };
            }
            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user is null || user.IsDeleted || user.IsBlocked)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Invalid email or password"
                };
            }
            if (await _userManager.IsLockedOutAsync(user))
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Account is locked out , please try again later"
                };
            }
            var result = await _signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
            if (result.IsNotAllowed)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Email is not confirmed , please confirm your email"
                };
            }
            if (!result.Succeeded)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Invalid email or password"
                };
            }
            var doctor = await _doctorRepository.GetByUserIdAsync(user.Id);
            if (doctor is null || doctor.ApprovalStatus != DoctorApprovalStatus.Rejected)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Only a rejected doctor registration can be resubmitted."
                };
            }
            var oldCertificate = doctor.Certificate;
            var newCertificate = await _fileService.SaveCertificateAsync(request.CertificateFile!);
            try
            {
                doctor.Certificate = newCertificate;
                doctor.ApprovalStatus = DoctorApprovalStatus.Pending;
                doctor.ReviewedAt = null;
                doctor.ReviewedByUserId = null;
                doctor.RejectionReason = null;
                await _doctorRepository.Update(doctor);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to resubmit the certificate of doctor {DoctorId}", doctor.Id);
                _fileService.DeleteCertificate(newCertificate);
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Failed to resubmit the certificate"
                };
            }
            // The old file is no longer needed (old values such as "MBBS" are not files, so nothing is deleted)
            _fileService.DeleteCertificate(oldCertificate);
            await NotifyAdminsAsync(
                user.Id,
                "Doctor resubmitted a certificate",
                $"Dr. {user.FullName} uploaded a new certificate and is waiting for approval.",
                doctor.Id);
            await SendEmailAsync(user, EmailTemplates.CertificateResubmitted(user.FullName));
            return new RegisterResponse
            {
                Success = true,
                Message = "Certificate uploaded. Your account will be activated after an admin reviews it."
            };
        }

        public async Task<ApiResponce<bool>> LogoutAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Data = false,
                    Message = "User not found"
                };
            }
            user.RefreshToken = null;
            user.RefreshTokenExpiration = null;
            await _userManager.UpdateAsync(user);
            return new ApiResponce<bool>
            {
                Success = true,
                Data = true,
                Message = "Logged out successfully"
            };
        }

        public async Task<LoginResponse> RefreshTokenAsync(TokenApiRequest request)
        {
            var Token = request.Token;
            var RefreshToken = request.RefreshToken;
            System.Security.Claims.ClaimsPrincipal principal;
            try
            {
                principal = _jwtService.GetPrincipalFromExpiredToken(Token);
            }
            catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
            {
                return new LoginResponse
                {
                    Success = false,
                    Message = "Invalid token"
                };
            }
            var userName = principal.Identity?.Name;
            var user = await _userManager.Users.FirstOrDefaultAsync(u => u.UserName == userName);
            if(user is null || user.IsDeleted || user.RefreshToken != RefreshToken || user.RefreshTokenExpiration <= DateTime.UtcNow)
            {
                return new LoginResponse
                {
                    Success = false,
                    Message = "User not found"
                };

            }
            if (user.IsBlocked)
            {
                return new LoginResponse
                {
                    Success = false,
                    Message = $"Your account has been blocked: {user.BlockReason}"
                };
            }
            var approvalError = await GetDoctorApprovalErrorAsync(user);
            if (approvalError is not null)
            {
                return new LoginResponse
                {
                    Success = false,
                    Message = approvalError
                };
            }
            var newToken = await _jwtService.GenerateTokenAsync(user);
            var newRefreshToken = _jwtService.GenerateRefreshToken();
            user.RefreshToken = newRefreshToken;
            user.RefreshTokenExpiration = DateTime.UtcNow.AddDays(7);

            await _userManager.UpdateAsync(user);

            return new LoginResponse
            {
                Success = true,
                Message = "Token refreshed successfully",
                Token = newToken,
                RefreshToken = newRefreshToken
            };
        }
    }
}
