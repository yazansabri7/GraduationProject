
using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DAL.Transaction.Interface;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Microsoft.Extensions.Logging;

namespace ChatSystem.BLL.Services
{
    public class DoctorPatientServices : IDoctorPatientServices
    {
        public const string NotConnectedMessage = "These users are not connected.";

        private readonly IDoctorPatientRepository _doctorPatientRepository;
        private readonly IDoctorRepository _doctorRepository;
        private readonly IPatientRepository _patientRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IChatRepository _chatRepository;
        private readonly INotificationService _notificationService;
        private readonly IUserRepository _userRepository;
        private readonly ILogger<DoctorPatientServices> _logger;
        private readonly IAuditService _auditService;

        public DoctorPatientServices(
            IDoctorPatientRepository doctorPatientRepository,
            IPatientRepository patientRepository,
            IDoctorRepository doctorRepository,
            IUnitOfWork unitOfWork,
            IChatRepository chatRepository,
            INotificationService notificationService,
            IUserRepository userRepository,
            ILogger<DoctorPatientServices> logger,
            IAuditService auditService)
        {
            _auditService = auditService;
            _doctorPatientRepository = doctorPatientRepository;
            _patientRepository = patientRepository;
            _doctorRepository = doctorRepository;
            _unitOfWork = unitOfWork;
            _chatRepository = chatRepository;
            _notificationService = notificationService;
            _userRepository = userRepository;
            _logger = logger;
        }

        public async Task<ApiResponce<DoctorPatientResponce>> AddDoctorPatientAsync(
            int doctorId,
            int patientId,
            string userIdForPatient)
        {
            var userIdForDoctor =
                await _doctorRepository.getUserIdByDoctorId(doctorId);

            if (userIdForDoctor is null)
            {
                return new ApiResponce<DoctorPatientResponce>
                {
                    Message = "Doctor not found.",
                    Success = false
                };
            }

            var (success, message) =
                await ValidateDoctorPatientAsync(doctorId, patientId);

            if (!success)
            {
                return new ApiResponce<DoctorPatientResponce>
                {
                    Message = message,
                    Success = false
                };
            }

            var patientName =
                await _userRepository.GetFullNameByIdAsync(userIdForPatient);

            var notificationForDoctor = new CreateNotificationRequest
            {
                Title = "New Patient Connected",
                ActorUserId = userIdForPatient,
                UserId = userIdForDoctor,
                Message = $"You have a new patient connected: {patientName}.",
                Type = NotificationType.PatientAssigned
            };

            Notification? notification = null;
            bool committed = false;

            try
            {
                await _unitOfWork.BeginTransactionAsync();

                // Atomic capacity check and increment
                var incremented = await _doctorRepository
                    .TryIncrementPatientCountAsync(doctorId);

                if (!incremented)
                {
                    await _unitOfWork.RollbackAsync();

                    return new ApiResponce<DoctorPatientResponce>
                    {
                        Message = "Doctor is not available or has reached maximum capacity.",
                        Success = false
                    };
                }

                // Re-link an inactive link, otherwise create a new one
                var existingLink = await _doctorPatientRepository
                    .GetByDoctorPatientAsync(doctorId, patientId, activeOnly: false);

                if (existingLink != null)
                {
                    existingLink.IsActive = true;
                    existingLink.UnlinkedAt = null;
                    existingLink.UnlinkedByUserId = null;
                }
                else
                {
                    await _doctorPatientRepository.AddAsync(
                        new DoctorPatient
                        {
                            DoctorId = doctorId,
                            PatientId = patientId
                        });
                }

                // Create Chat (an existing chat is reused)
                if (existingLink == null ||
                    await _chatRepository.GetByDoctorPatientAsync(doctorId, patientId) == null)
                {
                    await _chatRepository.AddAsync(
                        new Chat
                        {
                            DoctorId = doctorId,
                            PatientId = patientId
                        });
                }

                // Track notification without saving or sending
                notification = await _notificationService
                    .PrepareAsync(notificationForDoctor);

                // Save all changes in the same transaction
                await _unitOfWork.SaveChangesAsync();

                // Commit database transaction
                await _unitOfWork.CommitAsync();
                committed = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to connect doctor {DoctorId} with patient {PatientId}.",
                    doctorId,
                    patientId);

                if (!committed)
                {
                    try
                    {
                        await _unitOfWork.RollbackAsync();
                    }
                    catch (Exception rollbackEx)
                    {
                        _logger.LogError(
                            rollbackEx,
                            "Rollback failed for doctor {DoctorId} and patient {PatientId}.",
                            doctorId,
                            patientId);
                    }
                }

                return new ApiResponce<DoctorPatientResponce>
                {
                    Success = false,
                    Message = "Failed to connect doctor and patient."
                };
            }

            // Send SignalR only after successful commit
            if (notification != null && committed)
            {
                try
                {
                    await _notificationService.SendAsync(notification);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Doctor-patient connection committed, but notification {NotificationId} could not be delivered through SignalR.",
                        notification.Id);
                }
            }

            return new ApiResponce<DoctorPatientResponce>
            {
                Message = "Doctor and patient connected successfully.",
                Success = true
            };
        }

        public async Task<ApiResponce<bool>> UnlinkAsync(
            int doctorId,
            int patientId,
            string callerUserId,
            UnlinkedBy unlinkedBy)
        {
            try
            {
                await _unitOfWork.BeginTransactionAsync();

                // Atomic: only one caller can deactivate the active link
                var deactivated = await _doctorPatientRepository
                    .DeactivateAsync(doctorId, patientId, callerUserId);

                if (!deactivated)
                {
                    await _unitOfWork.RollbackAsync();

                    return new ApiResponce<bool>
                    {
                        Success = false,
                        Data = false,
                        Message = NotConnectedMessage
                    };
                }

                // Never below 0
                await _doctorRepository.DecrementPatientCountAsync(doctorId);

                // Saved in the same transaction as the unlink
                if (unlinkedBy == UnlinkedBy.Admin)
                {
                    var auditDoctor = await _doctorRepository.GetDoctorProfileAsync(doctorId);
                    var auditPatient = await _patientRepository.GetPatientProfileAsync(patientId);
                    await _auditService.LogAsync(AuditActions.LinkRemovedByAdmin, auditPatient?.UserId, "DoctorPatient",
                        $"{doctorId}-{patientId}", null, new { doctorName = auditDoctor?.User.FullName });
                    await _unitOfWork.SaveChangesAsync();
                }

                await _unitOfWork.CommitAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to unlink doctor {DoctorId} and patient {PatientId}.",
                    doctorId,
                    patientId);

                _auditService.Discard();

                try
                {
                    await _unitOfWork.RollbackAsync();
                }
                catch (Exception rollbackEx)
                {
                    _logger.LogError(
                        rollbackEx,
                        "Rollback failed for doctor {DoctorId} and patient {PatientId}.",
                        doctorId,
                        patientId);
                }

                return new ApiResponce<bool>
                {
                    Success = false,
                    Data = false,
                    Message = "Failed to unlink doctor and patient."
                };
            }

            // Notifications after the commit (a failure here must not fail the request)
            try
            {
                var doctor = await _doctorRepository.GetDoctorProfileAsync(doctorId);
                var patient = await _patientRepository.GetPatientProfileAsync(patientId);
                var chat = await _chatRepository.GetByDoctorPatientAsync(doctorId, patientId);

                if (doctor != null && patient != null)
                {
                    var doctorName = doctor.User.FullName;
                    var patientName = patient.User.FullName;

                    if (unlinkedBy != UnlinkedBy.Doctor)
                    {
                        // Patient or admin: the doctor is told
                        await _notificationService.CreateAsync(new CreateNotificationRequest
                        {
                            UserId = doctor.UserId,
                            ActorUserId = callerUserId,
                            Type = NotificationType.PatientUnlinked,
                            Title = "Connection ended",
                            Message = unlinkedBy == UnlinkedBy.Patient
                                ? $"{patientName} ended the connection with you."
                                : $"An administrator ended the connection between you and {patientName}.",
                            ReferenceId = chat?.Id
                        });
                    }

                    if (unlinkedBy != UnlinkedBy.Patient)
                    {
                        // Doctor or admin: the patient is told
                        await _notificationService.CreateAsync(new CreateNotificationRequest
                        {
                            UserId = patient.UserId,
                            ActorUserId = callerUserId,
                            Type = NotificationType.PatientUnlinked,
                            Title = "Connection ended",
                            Message = unlinkedBy == UnlinkedBy.Doctor
                                ? $"Dr. {doctorName} ended the connection with you."
                                : $"An administrator ended the connection between you and Dr. {doctorName}.",
                            ReferenceId = chat?.Id
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Doctor {DoctorId} and patient {PatientId} unlinked, but the notification failed.",
                    doctorId,
                    patientId);
            }

            return new ApiResponce<bool>
            {
                Success = true,
                Data = true,
                Message = "Connection ended successfully."
            };
        }

        public async Task<(bool Success, string? Message)>
            ValidateDoctorPatientAsync(
                int doctorId,
                int patientId)
        {
            var doctor = await _doctorRepository.GetDoctorProfileAsync(doctorId);

            if (doctor == null)
                return (false, "Doctor does not exist.");

            if (doctor.ApprovalStatus != DoctorApprovalStatus.Approved ||
                doctor.User.IsBlocked || doctor.User.IsDeleted)
                return (false, "Doctor is not available.");

            var patient = await _patientRepository.GetById(patientId);

            if (patient == null)
                return (false, "Patient does not exist.");

            var existingDoctorPatient =
                await _doctorPatientRepository.GetByDoctorPatientAsync(
                    doctorId, patientId, activeOnly: false);

            if (existingDoctorPatient is { IsActive: true })
                return (false, "Doctor and Patient are already connected.");

            return (true, null);
        }
    }
}
