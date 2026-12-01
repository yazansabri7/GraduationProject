using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Mapster;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Services
{
    public class MedicationService : IMedicationService
    {
        private readonly IMedicationRepository _medicationRepository;
        private readonly IPatientRepository _patientRepository;
        private readonly IDoctorPatientRepository _doctorPatientRepository;
        private readonly INotificationService _notificationService;
        private readonly IUserRepository _userRepository;
        private readonly ILogger<MedicationService> _logger;

        public MedicationService(IMedicationRepository medicationRepository 
            , IPatientRepository patientRepository
            , IDoctorPatientRepository doctorPatientRepository
            , INotificationService notificationService
            , IUserRepository userRepository
            , ILogger<MedicationService> logger)
        {
            _logger = logger;
            _medicationRepository = medicationRepository;
            _patientRepository = patientRepository;
            _doctorPatientRepository = doctorPatientRepository;
            _notificationService = notificationService;
            _userRepository = userRepository;
        }
        
        public async Task<ApiResponce<List<MedicationResponse>>> GetMedicationsByPatientIdAsync(string userId)
        {
            var patientId = await _patientRepository.getPatientIdByUserId(userId);
            if(patientId is null)
            {
               return new ApiResponce<List<MedicationResponse>>
               {
                   Success = false,
                   Message = "Patient not found.",
                   Data = null
               };
            }
            var medications = await _medicationRepository.GetMedicationsByPatientIdAsync(patientId.Value);
            return new ApiResponce<List<MedicationResponse>>
            {
                Success = true,
                Message = "Medications retrieved successfully.",
                Data = medications.Adapt<List<MedicationResponse>>()
            };
        }
        public async Task<ApiResponce<bool>> AddMedicationAsync(MedicationRequest request ,string doctorUserId)
        {
            var patient = await _patientRepository.GetById(request.PatientId);
            if(patient is null)
            {
                return new ApiResponce<bool>
                {
                    Success=false,
                    Message="Patient Not Found",
                    Data=false
                };
            }
            var isAssigned = await _doctorPatientRepository.IsDoctorAssignedToPatientAsync(doctorUserId, request.PatientId);
            if (!isAssigned)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Doctor is not assigned to this patient.",
                    Data = false
                };
            }
            
            var medication = request.Adapt<Medication>();
            await _medicationRepository.Create(medication);

            // Notify the patient (CreateAsync never throws, so the request still succeeds)
            var doctorName = await _userRepository.GetFullNameByIdAsync(doctorUserId);
            await _notificationService.CreateAsync(new CreateNotificationRequest
            {
                UserId = patient.UserId,
                ActorUserId = doctorUserId,
                Type = NotificationType.MedicationAdded,
                Title = "New medication added",
                Message = $"Dr. {doctorName} added {medication.Name} to your medications.",
                ReferenceId = medication.Id
            });

            return new ApiResponce<bool>
            {
                Success = true,
                Message = "Medication added successfully.",
                Data = true
            };
        }

        public async Task<ApiResponce<bool>> DeleteMedicationAsync(
      int id,
      string doctorUserId)
        {
            var medication = await _medicationRepository.GetById(id);

            if (medication is null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Medication not found.",
                    Data = false
                };
            }

            var isAssigned = await _doctorPatientRepository
                .IsDoctorAssignedToPatientAsync(doctorUserId, medication.PatientId);

            if (!isAssigned)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Doctor is not assigned to this patient.",
                    Data = false
                };
            }

            await _medicationRepository.DeleteById(medication.Id);

            return new ApiResponce<bool>
            {
                Success = true,
                Message = "Medication deleted successfully.",
                Data = true
            };
        }

        public async Task<ApiResponce<bool>> UpdateMedicationAsync(
            int id,
            MedicationRequest request,
            string doctorUserId)
        {
            var medication = await _medicationRepository.GetById(id);

            if (medication is null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Medication not found.",
                    Data = false
                };
            }

            var isAssigned = await _doctorPatientRepository
                .IsDoctorAssignedToPatientAsync(
                    doctorUserId,
                    medication.PatientId
                );

            if (!isAssigned)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Doctor is not assigned to this patient.",
                    Data = false
                };
            }

            // Prevent changing the medication's patient
            if (request.PatientId != medication.PatientId)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Cannot change medication patient.",
                    Data = false
                };
            }

            request.Adapt(medication);

            await _medicationRepository.Update(medication);

            return new ApiResponce<bool>
            {
                Success = true,
                Message = "Medication updated successfully.",
                Data = true
            };
        }

        public async Task<ApiResponce<bool>> AddMedicationForPatientAsync(PatientMedicationRequest request, string patientUserId)
        {
            try
            {
                var patientId = await _patientRepository.getPatientIdByUserId(patientUserId);
                if(patientId is null)
                {
                    return new ApiResponce<bool>
                    {
                        Success = false,
                        Message = "Patient not found.",
                        Data = false
                    };
                }
                var medication = new Medication
                {
                    Name = request.Name,
                    Dosage = request.Dosage,
                    Frequency = request.Frequency,
                    PatientId = patientId.Value
                };
                await _medicationRepository.Create(medication);
                return new ApiResponce<bool>
                {
                    Success = true,
                    Message = "Medication added successfully.",
                    Data = true
                };
            }
            catch (Exception error)
            {
                _logger.LogError(error, "Failed to add a medication for patient user {UserId}", patientUserId);
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "An error occurred while adding the medication.",
                    Data = false
                };
            }
        }

        public async Task<ApiResponce<bool>> UpdateMyMedicationAsync(
    int id,
    PatientMedicationRequest request,
    string userId)
        {
            var patientId = await _patientRepository
                .getPatientIdByUserId(userId);

            if (patientId is null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Patient not found.",
                    Data = false
                };
            }

            var medication = await _medicationRepository.GetById(id);

            if (medication is null || medication.PatientId != patientId.Value)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Medication not found.",
                    Data = false
                };
            }

            medication.Name = request.Name;
            medication.Dosage = request.Dosage;
            medication.Frequency = request.Frequency;

            await _medicationRepository.Update(medication);

            return new ApiResponce<bool>
            {
                Success = true,
                Message = "Medication updated successfully.",
                Data = true
            };
        }
        public async Task<ApiResponce<bool>> DeleteMyMedicationAsync(
    int id,
    string userId)
        {
            var patientId = await _patientRepository
                .getPatientIdByUserId(userId);

            if (patientId is null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Patient not found.",
                    Data = false
                };
            }

            var medication = await _medicationRepository.GetById(id);

            if (medication is null || medication.PatientId != patientId.Value)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Medication not found.",
                    Data = false
                };
            }

            var deleted = await _medicationRepository.DeleteById(id);

            if (!deleted)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Medication could not be deleted.",
                    Data = false
                };
            }

            return new ApiResponce<bool>
            {
                Success = true,
                Message = "Medication deleted successfully.",
                Data = true
            };
        }

        public async Task<ApiResponce<List<MedicationResponse>>> GetPatientMedicationsForDoctorAsync(int patientId, string doctorUserId)
        {
            var isAssigned = await _doctorPatientRepository.IsDoctorAssignedToPatientAsync(doctorUserId, patientId);
            if(!isAssigned)
            {
                return new ApiResponce<List<MedicationResponse>>
                {
                    Success = false,
                    Message = "Doctor is not assigned to this patient.",
                    Data = null
                };
            }
            var medications = await _medicationRepository.GetMedicationsByPatientIdAsync(patientId);
            var response = medications.Adapt<List<MedicationResponse>>();
            return new ApiResponce<List<MedicationResponse>>
            {
                Success = true,
                Message = "Medications retrieved successfully.",
                Data = response
            };
        }
    }
}
