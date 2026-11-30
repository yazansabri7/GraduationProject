using ChatSystem.DTO.DtoResponce;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Interfaces
{
    public interface IHealthAnalysisService
    {
        // Patient analyzes their own latest readings
        Task<ApiResponce<HealthAnalysisResponse>> AnalyzeMyReadingsAsync(
            string patientUserId, string lang, bool force, CancellationToken cancellationToken = default);

        // Doctor analyzes the latest readings of an assigned patient
        Task<ApiResponce<HealthAnalysisResponse>> AnalyzePatientForDoctorAsync(
            string doctorUserId, int patientId, string lang, bool force, CancellationToken cancellationToken = default);

        Task<ApiResponce<List<HealthAnalysisResponse>>> GetMyHistoryAsync(
            string patientUserId, int take);

        Task<ApiResponce<List<HealthAnalysisResponse>>> GetPatientHistoryForDoctorAsync(
            string doctorUserId, int patientId, int take);
    }
}
