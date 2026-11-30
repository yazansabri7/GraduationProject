using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Services
{
    // Bound to the "Gemini" configuration section.
    // ApiKey must come from User Secrets (dotnet user-secrets) or the Gemini__ApiKey environment variable.
    public class GeminiOptions
    {
        public const string SectionName = "Gemini";

        public string ApiKey { get; set; } = string.Empty;

        // Ordered list: the first model is tried first, the rest are fallbacks
        public List<string> Models { get; set; } = new();

        // Legacy single-model setting (used only when Models is empty)
        public string? Model { get; set; }

        // Per-attempt timeout (one HTTP call to one model)
        public int TimeoutSeconds { get; set; } = 20;

        // Total time budget for the whole AnalyzeAsync call (all models and retries)
        public int TotalTimeoutSeconds { get; set; } = 45;

        // Effective ordered model list (Models, or the legacy Model as a one-item list)
        public List<string> GetModels()
        {
            var models = Models
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => m.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (models.Count == 0 && !string.IsNullOrWhiteSpace(Model))
            {
                models.Add(Model.Trim());
            }

            return models;
        }
    }
}
