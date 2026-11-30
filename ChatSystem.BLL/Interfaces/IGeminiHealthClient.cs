using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Interfaces
{
    public interface IGeminiHealthClient
    {
        // Sends the analysis input JSON to Gemini and returns the structured result.
        // Never throws for AI-side failures: check GeminiHealthResult.Success / ErrorMessage.
        Task<GeminiHealthResult> AnalyzeAsync(string inputJson, CancellationToken cancellationToken = default);
    }

    public class GeminiHealthResult
    {
        public bool Success { get; set; }
        // Friendly message that is safe to return to the caller
        public string? ErrorMessage { get; set; }
        public GeminiAnalysis? Analysis { get; set; }
        public string ModelName { get; set; } = string.Empty;
    }

    public class GeminiAnalysis
    {
        public string? OverallStatus { get; set; }
        public string? RiskLevel { get; set; }
        public double RiskScore { get; set; }
        public string? Summary { get; set; }
        public string? BloodPressureAssessment { get; set; }
        public string? GlucoseAssessment { get; set; }
        public string? Trend { get; set; }
        public string? Urgency { get; set; }
        public List<string>? Recommendations { get; set; }
        public List<GeminiSuggestedMedication>? SuggestedMedications { get; set; }
        public List<string>? WarningSigns { get; set; }
        public bool ShouldContactDoctor { get; set; }
        public string? Disclaimer { get; set; }
    }

    public class GeminiSuggestedMedication
    {
        public string? Name { get; set; }
        public string? Purpose { get; set; }
        public string? Notes { get; set; }
    }
}
