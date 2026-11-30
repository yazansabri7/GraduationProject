using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.DTO.DtoResponce
{
    public class SuggestedMedicationResponse
    {
        public string Name { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public string? Notes { get; set; }
    }

    public class HealthAnalysisResponse
    {
        public int Id { get; set; }
        public int PatientId { get; set; }
        public DateTime CreatedAt { get; set; }
        public int ReadingsAnalyzed { get; set; }

        public string OverallStatus { get; set; } = string.Empty;   // Good / Stable / NeedsAttention / Critical
        public string RiskLevel { get; set; } = string.Empty;       // Low / Medium / High
        public double RiskScore { get; set; }                       // 0..1
        public string Summary { get; set; } = string.Empty;
        public string? BloodPressureAssessment { get; set; }
        public string? GlucoseAssessment { get; set; }
        public string Trend { get; set; } = string.Empty;           // Improving / Stable / Worsening / InsufficientData
        public string Urgency { get; set; } = string.Empty;         // Routine / Soon / Urgent / Emergency

        public List<string> Recommendations { get; set; } = new();
        public List<SuggestedMedicationResponse> SuggestedMedications { get; set; } = new();
        public List<string> WarningSigns { get; set; } = new();

        public bool ShouldContactDoctor { get; set; }
        public bool RequiresDoctorConsultation { get; set; } = true;
        public string Disclaimer { get; set; } = string.Empty;
        public bool SafetyOverrideApplied { get; set; }
        public bool IsCached { get; set; }
        public string? ModelName { get; set; }
    }
}
