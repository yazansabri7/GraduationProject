using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DAL.Transaction.Interface;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ChatSystem.BLL.Services
{
    public class HealthAnalysisService : IHealthAnalysisService
    {
        private const int ReadingsToAnalyze = 5;

        private static readonly string[] OverallStatuses = { "Good", "Stable", "NeedsAttention", "Critical" };
        private static readonly string[] RiskLevels = { "Low", "Medium", "High" };
        private static readonly string[] Trends = { "Improving", "Stable", "Worsening", "InsufficientData" };
        private static readonly string[] Urgencies = { "Routine", "Soon", "Urgent", "Emergency" };

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };

        private readonly IReadingRepository _readingRepository;
        private readonly IPatientRepository _patientRepository;
        private readonly IMedicationRepository _medicationRepository;
        private readonly IDoctorPatientRepository _doctorPatientRepository;
        private readonly IAlertRepository _alertRepository;
        private readonly IGeminiHealthClient _geminiClient;
        private readonly INotificationService _notificationService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<HealthAnalysisService> _logger;

        public HealthAnalysisService(
            IReadingRepository readingRepository,
            IPatientRepository patientRepository,
            IMedicationRepository medicationRepository,
            IDoctorPatientRepository doctorPatientRepository,
            IAlertRepository alertRepository,
            IGeminiHealthClient geminiClient,
            INotificationService notificationService,
            IUnitOfWork unitOfWork,
            ILogger<HealthAnalysisService> logger)
        {
            _readingRepository = readingRepository;
            _patientRepository = patientRepository;
            _medicationRepository = medicationRepository;
            _doctorPatientRepository = doctorPatientRepository;
            _alertRepository = alertRepository;
            _geminiClient = geminiClient;
            _notificationService = notificationService;
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<ApiResponce<HealthAnalysisResponse>> AnalyzeMyReadingsAsync(
            string patientUserId, string lang, bool force, CancellationToken cancellationToken = default)
        {
            var patientId = await _patientRepository.getPatientIdByUserId(patientUserId);
            if (patientId is null)
            {
                return Fail<HealthAnalysisResponse>("Patient not found");
            }

            return await AnalyzeAsync(patientId.Value, patientUserId, lang, force, requestedByDoctor: false, cancellationToken);
        }

        public async Task<ApiResponce<HealthAnalysisResponse>> AnalyzePatientForDoctorAsync(
            string doctorUserId, int patientId, string lang, bool force, CancellationToken cancellationToken = default)
        {
            if (!await _doctorPatientRepository.IsDoctorAssignedToPatientAsync(doctorUserId, patientId))
            {
                return Fail<HealthAnalysisResponse>("You are not assigned to this patient");
            }

            return await AnalyzeAsync(patientId, doctorUserId, lang, force, requestedByDoctor: true, cancellationToken);
        }

        public async Task<ApiResponce<List<HealthAnalysisResponse>>> GetMyHistoryAsync(
            string patientUserId, int take)
        {
            var patientId = await _patientRepository.getPatientIdByUserId(patientUserId);
            if (patientId is null)
            {
                return Fail<List<HealthAnalysisResponse>>("Patient not found");
            }

            return await GetHistoryAsync(patientId.Value, take);
        }

        public async Task<ApiResponce<List<HealthAnalysisResponse>>> GetPatientHistoryForDoctorAsync(
            string doctorUserId, int patientId, int take)
        {
            if (!await _doctorPatientRepository.IsDoctorAssignedToPatientAsync(doctorUserId, patientId))
            {
                return Fail<List<HealthAnalysisResponse>>("You are not assigned to this patient");
            }

            return await GetHistoryAsync(patientId, take);
        }

        // ---------------------------------------------------------------------
        // Core flow
        // ---------------------------------------------------------------------
        private async Task<ApiResponce<HealthAnalysisResponse>> AnalyzeAsync(
            int patientId, string requestedByUserId, string lang, bool force, bool requestedByDoctor,
            CancellationToken cancellationToken)
        {
            // 1. Latest readings (newest first from the repository)
            var latest = await _readingRepository.GetLatestReadingsAsync(patientId, ReadingsToAnalyze);
            if (latest.Count == 0)
            {
                return Fail<HealthAnalysisResponse>("No readings to analyze");
            }

            var patient = await _patientRepository.GetPatientProfileAsync(patientId);
            if (patient is null)
            {
                return Fail<HealthAnalysisResponse>("Patient not found");
            }

            // 2. Oldest -> newest and build the AI input
            var readings = latest.AsEnumerable().Reverse().ToList();
            var isArabic = string.Equals(lang, "ar", StringComparison.OrdinalIgnoreCase);
            var medications = await _medicationRepository.GetMedicationsByPatientIdAsync(patientId);

            var inputJson = BuildInputJson(patient, readings, medications, isArabic);

            // 3. Cache by input hash
            var inputHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(inputJson)));

            if (!force)
            {
                var lastAlert = await _alertRepository.GetLatestByPatientIdAsync(patientId);
                if (lastAlert is not null &&
                    string.Equals(lastAlert.InputHash, inputHash, StringComparison.OrdinalIgnoreCase))
                {
                    return Ok(MapAlert(lastAlert, isCached: true), "Analysis retrieved successfully");
                }
            }

            // 4. Call Gemini
            var ai = await _geminiClient.AnalyzeAsync(inputJson, cancellationToken);
            if (!ai.Success || ai.Analysis is null)
            {
                return Fail<HealthAnalysisResponse>(ai.ErrorMessage ?? "AI service is temporarily unavailable");
            }

            var details = Normalize(ai.Analysis, readings.Count);
            var riskLevel = ParseRisk(details.RiskLevel);

            // 5. Safety override (code, not AI)
            var overrideApplied = ApplySafetyOverride(details, readings, ref riskLevel, isArabic);

            // 6. Always require a doctor + fixed disclaimer
            details.RequiresDoctorConsultation = true;
            details.Disclaimer = isArabic ? DisclaimerAr : DisclaimerEn;
            details.SafetyOverrideApplied = overrideApplied;
            if (overrideApplied || riskLevel != RiskLevel.Low)
            {
                details.ShouldContactDoctor = true;
            }

            // 7. Save alert (+ notifications for High risk)
            var alert = new Alert
            {
                PatientId = patientId,
                Message = details.Summary,
                RiskLevel = riskLevel,
                Probability = details.RiskScore,
                CreatedAt = DateTime.UtcNow,
                IsRead = false,
                Status = details.OverallStatus,
                ReadingsAnalyzed = readings.Count,
                InputHash = inputHash,
                ModelName = ai.ModelName,
                DetailsJson = JsonSerializer.Serialize(details, JsonOptions),
                RequestedByUserId = requestedByUserId
            };

            var notifications = new List<Notification>();

            try
            {
                // 8. High risk -> notify linked doctors
                if (riskLevel == RiskLevel.High)
                {
                    // Doctor-requested: notify only that doctor. Patient-requested: notify all linked doctors.
                    var doctorUserIds = requestedByDoctor
                        ? new List<string> { requestedByUserId }
                        : await _doctorPatientRepository.GetDoctorUserIdsForPatientAsync(patientId);
                    if (doctorUserIds.Count > 0)
                    {
                        await SaveWithNotificationsAsync(alert, doctorUserIds, patient, notifications);
                    }
                    else
                    {
                        await _alertRepository.AddAsync(alert);
                        await _unitOfWork.SaveChangesAsync();
                    }
                }
                else
                {
                    await _alertRepository.AddAsync(alert);
                    await _unitOfWork.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save AI health analysis for patient {PatientId}", patientId);
                return Fail<HealthAnalysisResponse>("Failed to save the analysis");
            }

            // SignalR delivery only after everything is committed
            foreach (var notification in notifications)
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
            }

            // 9. Map
            return Ok(MapAlert(alert, isCached: false), "Analysis completed successfully");
        }

        // The notification ReferenceId needs the generated alert.Id, so the alert is saved first
        // and the notifications second - both inside one transaction (all-or-nothing).
        private async Task SaveWithNotificationsAsync(
            Alert alert,
            List<string> doctorUserIds,
            Patient patient,
            List<Notification> notifications)
        {
            var patientName = patient.User?.FullName ?? "A patient";
            if (patientName.Length > 100)
            {
                patientName = patientName[..100];
            }

            await _unitOfWork.BeginTransactionAsync();
            try
            {
                await _alertRepository.AddAsync(alert);
                await _unitOfWork.SaveChangesAsync(); // alert.Id is generated here

                foreach (var doctorUserId in doctorUserIds)
                {
                    var notification = await _notificationService.PrepareAsync(new CreateNotificationRequest
                    {
                        UserId = doctorUserId,
                        ActorUserId = patient.UserId,
                        Type = NotificationType.CriticalReading,
                        Title = "High risk alert",
                        Message = $"AI analysis flagged {patientName} as high risk. Please review the latest readings.",
                        ReferenceId = alert.Id
                    });
                    notifications.Add(notification);
                }

                await _unitOfWork.SaveChangesAsync();
                await _unitOfWork.CommitAsync();
            }
            catch
            {
                await _unitOfWork.RollbackAsync();
                notifications.Clear();
                throw;
            }
        }

        private async Task<ApiResponce<List<HealthAnalysisResponse>>> GetHistoryAsync(int patientId, int take)
        {
            take = Math.Clamp(take, 1, 50);
            var alerts = await _alertRepository.GetHistoryByPatientIdAsync(patientId, take);

            return new ApiResponce<List<HealthAnalysisResponse>>
            {
                Success = true,
                Message = "History retrieved successfully",
                Data = alerts.Select(a => MapAlert(a, isCached: false)).ToList()
            };
        }

        // ---------------------------------------------------------------------
        // Input building
        // ---------------------------------------------------------------------
        private static string BuildInputJson(
            Patient patient,
            List<Reading> readings,
            List<Medication> medications,
            bool isArabic)
        {
            var heightCm = patient.Height > 0 && patient.Height <= 3 ? patient.Height * 100 : patient.Height;
            double? bmi = heightCm > 0 && patient.Weight > 0
                ? Math.Round(patient.Weight / Math.Pow(heightCm / 100.0, 2), 1)
                : null;

            var input = new
            {
                outputLanguage = isArabic ? "Arabic" : "English",
                patient = new
                {
                    age = patient.Age,
                    gender = patient.User?.Gender.ToString(),
                    heightCm = Math.Round(heightCm, 1),
                    weightKg = Math.Round(patient.Weight, 1),
                    bmi,
                    currentMedications = medications.Select(m => new
                    {
                        name = m.Name,
                        dosage = m.Dosage,
                        frequency = m.Frequency
                    }).ToList()
                },
                readings = readings.Select(r => new
                {
                    timestamp = r.Timestamp.ToString("yyyy-MM-ddTHH:mm:ss"),
                    systolic = r.BloodPressure?.Systolic,
                    diastolic = r.BloodPressure?.Diastolic,
                    glucoseMgDl = r.GlucoseReading?.GlucoseLevel
                }).ToList()
            };

            return JsonSerializer.Serialize(input, JsonOptions);
        }

        // ---------------------------------------------------------------------
        // Validation / normalization of the AI output
        // ---------------------------------------------------------------------
        private static HealthAnalysisDetails Normalize(GeminiAnalysis ai, int readingsCount)
        {
            var score = double.IsNaN(ai.RiskScore) ? 0 : Math.Clamp(ai.RiskScore, 0.0, 1.0);

            var riskLevel = MatchEnum(ai.RiskLevel, RiskLevels)
                ?? (score >= 0.67 ? "High" : score >= 0.34 ? "Medium" : "Low");

            var status = MatchEnum(ai.OverallStatus, OverallStatuses)
                ?? (riskLevel == "High" ? "Critical" : riskLevel == "Medium" ? "NeedsAttention" : "Stable");

            var urgency = MatchEnum(ai.Urgency, Urgencies)
                ?? (riskLevel == "High" ? "Urgent" : riskLevel == "Medium" ? "Soon" : "Routine");

            var trend = MatchEnum(ai.Trend, Trends) ?? "InsufficientData";
            if (readingsCount < 3)
            {
                trend = "InsufficientData";
            }

            return new HealthAnalysisDetails
            {
                OverallStatus = status,
                RiskLevel = riskLevel,
                RiskScore = score,
                Summary = ai.Summary?.Trim() ?? string.Empty,
                BloodPressureAssessment = ai.BloodPressureAssessment?.Trim(),
                GlucoseAssessment = ai.GlucoseAssessment?.Trim(),
                Trend = trend,
                Urgency = urgency,
                Recommendations = (ai.Recommendations ?? new()).Where(s => !string.IsNullOrWhiteSpace(s)).ToList(),
                SuggestedMedications = (ai.SuggestedMedications ?? new())
                    .Where(m => !string.IsNullOrWhiteSpace(m.Name))
                    .Select(m => new SuggestedMedicationResponse
                    {
                        Name = m.Name!.Trim(),
                        Purpose = m.Purpose?.Trim() ?? string.Empty,
                        Notes = m.Notes?.Trim()
                    }).ToList(),
                WarningSigns = (ai.WarningSigns ?? new()).Where(s => !string.IsNullOrWhiteSpace(s)).ToList(),
                ShouldContactDoctor = ai.ShouldContactDoctor
            };
        }

        private static string? MatchEnum(string? value, string[] allowed) =>
            allowed.FirstOrDefault(a => string.Equals(a, value?.Trim(), StringComparison.OrdinalIgnoreCase));

        private static RiskLevel ParseRisk(string value) =>
            Enum.Parse<RiskLevel>(value, ignoreCase: true);

        // ---------------------------------------------------------------------
        // Safety override: a fixed clinical floor that the AI cannot lower
        // ---------------------------------------------------------------------
        private static bool ApplySafetyOverride(
            HealthAnalysisDetails details,
            List<Reading> readingsOldestFirst,
            ref RiskLevel riskLevel,
            bool isArabic)
        {
            // Latest BP reading and latest glucose reading (they may be on different readings)
            var bp = readingsOldestFirst.LastOrDefault(r => r.BloodPressure is not null)?.BloodPressure;
            var glucose = readingsOldestFirst.LastOrDefault(r => r.GlucoseReading is not null)?.GlucoseReading?.GlucoseLevel;

            var isHigh =
                (bp is not null && (bp.Systolic >= 180 || bp.Diastolic >= 120)) ||
                (glucose is not null && (glucose < 54 || glucose >= 300));

            var isMedium = isHigh ||
                (bp is not null && (bp.Systolic >= 140 || bp.Diastolic >= 90 || bp.Systolic < 90 || bp.Diastolic < 60)) ||
                (glucose is not null && (glucose < 70 || glucose > 250));

            var applied = false;

            if (isHigh)
            {
                if (riskLevel != RiskLevel.High)
                {
                    riskLevel = RiskLevel.High;
                    applied = true;
                }
                if (Rank(details.Urgency, Urgencies) < Rank("Urgent", Urgencies))
                {
                    details.Urgency = "Urgent";
                    applied = true;
                }
                if (Rank(details.OverallStatus, OverallStatuses) < Rank("Critical", OverallStatuses))
                {
                    details.OverallStatus = "Critical";
                    applied = true;
                }
                details.RiskScore = Math.Max(details.RiskScore, 0.67);
            }
            else if (isMedium)
            {
                if (riskLevel == RiskLevel.Low)
                {
                    riskLevel = RiskLevel.Medium;
                    applied = true;
                }
                if (Rank(details.Urgency, Urgencies) < Rank("Soon", Urgencies))
                {
                    details.Urgency = "Soon";
                    applied = true;
                }
                if (Rank(details.OverallStatus, OverallStatuses) < Rank("NeedsAttention", OverallStatuses))
                {
                    details.OverallStatus = "NeedsAttention";
                    applied = true;
                }
                if (riskLevel == RiskLevel.Medium)
                {
                    details.RiskScore = Math.Max(details.RiskScore, 0.34);
                }
            }

            if (applied)
            {
                details.RiskLevel = riskLevel.ToString();
                details.Recommendations.Insert(0, isArabic ? OverrideNoteAr : OverrideNoteEn);
            }

            return applied;
        }

        private static int Rank(string value, string[] ordered) => Array.IndexOf(ordered, value);

        // ---------------------------------------------------------------------
        // Mapping
        // ---------------------------------------------------------------------
        private static HealthAnalysisResponse MapAlert(Alert alert, bool isCached)
        {
            HealthAnalysisDetails details;
            try
            {
                details = string.IsNullOrWhiteSpace(alert.DetailsJson)
                    ? new HealthAnalysisDetails()
                    : JsonSerializer.Deserialize<HealthAnalysisDetails>(alert.DetailsJson, JsonOptions)
                        ?? new HealthAnalysisDetails();
            }
            catch (JsonException)
            {
                details = new HealthAnalysisDetails();
            }

            return new HealthAnalysisResponse
            {
                Id = alert.Id,
                PatientId = alert.PatientId,
                CreatedAt = alert.CreatedAt,
                ReadingsAnalyzed = alert.ReadingsAnalyzed,
                OverallStatus = alert.Status ?? details.OverallStatus,
                RiskLevel = alert.RiskLevel.ToString(),
                RiskScore = alert.Probability,
                Summary = alert.Message,
                BloodPressureAssessment = details.BloodPressureAssessment,
                GlucoseAssessment = details.GlucoseAssessment,
                Trend = details.Trend,
                Urgency = details.Urgency,
                Recommendations = details.Recommendations,
                SuggestedMedications = details.SuggestedMedications,
                WarningSigns = details.WarningSigns,
                ShouldContactDoctor = details.ShouldContactDoctor,
                RequiresDoctorConsultation = true,
                Disclaimer = details.Disclaimer,
                SafetyOverrideApplied = details.SafetyOverrideApplied,
                IsCached = isCached,
                ModelName = alert.ModelName
            };
        }

        private static ApiResponce<T> Ok<T>(T data, string message) => new()
        {
            Success = true,
            Message = message,
            Data = data
        };

        private static ApiResponce<T> Fail<T>(string message) => new()
        {
            Success = false,
            Message = message
        };

        private const string DisclaimerAr =
            "هذا التحليل استرشادي فقط ولا يغني عن استشارة الطبيب. لا تبدأ أو توقف أي دواء دون موافقة طبيبك.";
        private const string DisclaimerEn =
            "This analysis is for guidance only and does not replace consulting your doctor. Do not start or stop any medication without your doctor's approval.";
        private const string OverrideNoteAr =
            "قراءاتك الأخيرة خارج النطاق الآمن، يرجى التواصل مع طبيبك في أقرب وقت.";
        private const string OverrideNoteEn =
            "Your latest readings are outside the safe range. Please contact your doctor as soon as possible.";

        // What is stored in Alert.DetailsJson (everything not already a column on Alert)
        private class HealthAnalysisDetails
        {
            public string OverallStatus { get; set; } = string.Empty;
            public string RiskLevel { get; set; } = string.Empty;
            public double RiskScore { get; set; }
            public string Summary { get; set; } = string.Empty;
            public string? BloodPressureAssessment { get; set; }
            public string? GlucoseAssessment { get; set; }
            public string Trend { get; set; } = string.Empty;
            public string Urgency { get; set; } = string.Empty;
            public List<string> Recommendations { get; set; } = new();
            public List<SuggestedMedicationResponse> SuggestedMedications { get; set; } = new();
            public List<string> WarningSigns { get; set; } = new();
            public bool ShouldContactDoctor { get; set; }
            public bool RequiresDoctorConsultation { get; set; } = true;
            public string Disclaimer { get; set; } = string.Empty;
            public bool SafetyOverrideApplied { get; set; }
        }
    }
}
