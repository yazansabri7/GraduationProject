using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Classes;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Mapster;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Services
{
    public class DoctorServices : IDoctorServices
    {
        private readonly IDoctorRepository _doctorRepository;
        private readonly IDoctorPatientRepository _doctorPatientRepository;
        private readonly IPatientRepository _patientRepository;
        private readonly IFileService _fileService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ILogger<DoctorServices> _logger;
        public DoctorServices(IDoctorRepository doctorRepository , IDoctorPatientRepository doctorPatientRepository , IPatientRepository patientRepository , IFileService fileService , IHttpContextAccessor httpContextAccessor , ILogger<DoctorServices> logger)
        {
            _httpContextAccessor = httpContextAccessor;
            _logger = logger;
            _doctorRepository = doctorRepository;
            _doctorPatientRepository = doctorPatientRepository;
            _patientRepository = patientRepository;
            _fileService = fileService;
        }

        public async Task<ApiResponce<CertificateFileResponse>> GetMyCertificateAsync(string userId)
        {
            var doctorId = await _doctorRepository.getDoctorIdByUserId(userId);
            if (doctorId == null)
            {
                return new ApiResponce<CertificateFileResponse>
                {
                    Success = false,
                    Message = "Doctor not found."
                };
            }
            return await GetCertificateByDoctorIdAsync(doctorId.Value);
        }

        public async Task<ApiResponce<CertificateFileResponse>> GetCertificateByDoctorIdAsync(int doctorId)
        {
            var doctor = await _doctorRepository.GetById(doctorId);
            if (doctor is null)
            {
                return new ApiResponce<CertificateFileResponse>
                {
                    Success = false,
                    Message = "Doctor not found."
                };
            }
            // Old values such as "MBBS" are not files, so they are treated as "no certificate file"
            var path = _fileService.GetCertificatePath(doctor.Certificate);
            if (path is null)
            {
                return new ApiResponce<CertificateFileResponse>
                {
                    Success = false,
                    Message = "No certificate file found for this doctor."
                };
            }
            if (!new FileExtensionContentTypeProvider().TryGetContentType(path, out var contentType))
            {
                contentType = "application/octet-stream";
            }
            return new ApiResponce<CertificateFileResponse>
            {
                Success = true,
                Message = "Certificate retrieved successfully.",
                Data = new CertificateFileResponse
                {
                    FilePath = path,
                    ContentType = contentType,
                    DownloadName = "certificate" + Path.GetExtension(path)
                }
            };
        }

        public async Task<ApiResponce<IEnumerable<DoctorResponse>>> GetAvailableDoctorsAsync()
        {
            try
            {
                var doctors = await _doctorRepository.GetAvailableDoctorsAsync();

                var doctorResponses = new List<DoctorResponse>();

                foreach (var doctor in doctors)
                {
                    var doctorResponse = new DoctorResponse
                    {
                        Id = doctor.Id,
                        DoctorName = doctor.User.FullName,
                        Specialization = doctor.Specialization,
                        ProfileImage = ProfilePictureUrl.Build(
                            _httpContextAccessor.HttpContext?.Request,
                            doctor.User.ProfilePicture),
                        IsAvailable = doctor.IsAvailable
                    };

                    doctorResponses.Add(doctorResponse);
                }

                return new ApiResponce<IEnumerable<DoctorResponse>>
                {
                    Success = true,
                    Message = "Available doctors retrieved successfully.",
                    Data = doctorResponses
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve available doctors");
                return new ApiResponce<IEnumerable<DoctorResponse>>
                {
                    Success = false,
                    Message = "An error occurred while retrieving available doctors."
                };
            }
        }

        public async Task<ApiResponce<int>> GetDoctorIdByUserId(string userId)
        {
            var doctorId = await _doctorRepository.getDoctorIdByUserId(userId);

            if (doctorId == null)
            {
                return new ApiResponce<int>
                {
                    Success = false,
                    Message = "This userId does not exist."
                };
            }
            return new ApiResponce<int>
            {
                Success = true,
                Message = "Doctor ID retrieved successfully.",
                Data = doctorId.Value,
            };
        }

        public async Task<ApiResponce<DoctorProfileResponse>> GetDoctorProfileAsync(string userId, HttpRequest request)
        {
            var doctorId = await _doctorRepository.getDoctorIdByUserId(userId);
            if(doctorId == null)
            {
                return new ApiResponce<DoctorProfileResponse>
                {
                    Success = false,
                    Message = "Doctor not found."
                };
            }
            var doctor = await _doctorRepository.GetDoctorProfileAsync(doctorId.Value);
            var response = doctor.BuildAdapter().AddParameters("Scheme", request.Scheme).AddParameters("Host", request.Host).AdaptToType<DoctorProfileResponse>();
            return new ApiResponce<DoctorProfileResponse>
            {
                Success = true,
                Message = "Doctor profile retrieved successfully.",
                Data = response
            };
        }

        public async Task<ApiResponce<List<PatientResponse>>> GetMyPatient(string userId , HttpRequest request)
        {
            var doctorId = await _doctorRepository.getDoctorIdByUserId(userId);
            if(doctorId == null)
            {
                return new ApiResponce<List<PatientResponse>>
                {
                    Success = false,
                    Message = "Doctor not found."
                };
            }
            var patients = await _doctorPatientRepository.GetMyPatientsAsync(doctorId.Value);
            var response = patients.BuildAdapter().AddParameters("Scheme", request.Scheme).AddParameters("Host", request.Host).AdaptToType<List<PatientResponse>>();
            return new ApiResponce<List<PatientResponse>>
            {
                Success = true,
                Message = "Patients retrieved successfully.",
                Data = response
            };
        }

        public async Task<ApiResponce<PatientProfileResponse>> GetPatientDetailsAsync(string doctorUserId, int patientId, HttpRequest request)
        {
            var doctorId = await _doctorRepository.getDoctorIdByUserId(doctorUserId);
            if (doctorId == null)
            {
                return new ApiResponce<PatientProfileResponse>
                {
                    Success = false,
                    Message = "Doctor not found."
                };
            }
            var patientCheck = await _patientRepository.GetById(patientId);
            if(patientCheck == null)
            {
                return new ApiResponce<PatientProfileResponse>
                {
                    Success = false,
                    Message = "Patient not found."
                };
            }
            var isAssigned = await _doctorPatientRepository.IsDoctorAssignedToPatientAsync(doctorUserId, patientId);
            if (!isAssigned)
            {
                return new ApiResponce<PatientProfileResponse>
                {
                    Success = false,
                    Message = "Patient not assigned to this doctor."
                };
            }

            var patient = await _patientRepository.GetPatientProfileAsync(patientId);
            if (patient is null || patient.User is null)
            {
                return new ApiResponce<PatientProfileResponse>
                {
                    Success = false,
                    Message = "Patient not found"
                };
            }
            var response = patient.BuildAdapter().AddParameters("Scheme", request.Scheme).AddParameters("Host", request.Host).AdaptToType<PatientProfileResponse>();
            return new ApiResponce<PatientProfileResponse>
            {
                Success = true,
                Message = "Patient details retrieved successfully.",
                Data = response
            };
        }

        public async Task<ApiResponce<string>> GetUserIdByDoctorId(int doctorId)
        {
            var doctor = await _doctorRepository.getUserIdByDoctorId(doctorId);

            if (doctor == null)
            {
                return new ApiResponce<string>
                {
                    Success = false,
                    Message = "Doctor not found."
                };
            }

            return new ApiResponce<string>
            {
                Success = true,
                Message="Done.",
                Data = doctor
            };
        }

        public async Task<ApiResponce<bool>> UpdateDoctorProfileAsync(string userId, UpdateDoctorProfileRequest request)
        {
            var doctorId = await _doctorRepository.getDoctorIdByUserId(userId);
            if (doctorId == null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Message = "Doctor not found."
                };
            }

            var doctor = await _doctorRepository.GetDoctorProfileAsync(doctorId.Value);
            if (doctor is null || doctor.User is null)
            {
                return new ApiResponce<bool>
                {
                    Success = false,
                    Data = false,
                    Message = "Doctor not found"
                };
            }
            // Update ApplicationUser properties
            if (request.FullName != null)
                doctor.User.FullName = request.FullName.Trim();

            if (request.PhoneNumber != null)
                doctor.User.PhoneNumber = request.PhoneNumber.Trim();

            if (request.City != null)
                doctor.User.City = request.City.Trim();

            // Save changes
            await _doctorRepository.SaveChangesAsync();

            return new ApiResponce<bool>
            {
                Success = true,
                Data = true,
                Message = "Doctor profile updated successfully"
            };
        }
    }
}
