using ChatSystem.BLL.Interfaces;
using System.Collections.Concurrent;
using System.Text.Json;

namespace ChatSystem.Tests.Infrastructure;

public record SentEmail(string To, string Subject, string Html, string Text);

// Records every email instead of sending it
public class FakeEmailService : IEmailService
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    public IReadOnlyList<SentEmail> All => _sent.ToList();

    public Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        _sent.Enqueue(new SentEmail(email, subject, htmlMessage, string.Empty));
        return Task.CompletedTask;
    }

    public Task SendEmailAsync(string email, string subject, string htmlMessage, string textMessage)
    {
        _sent.Enqueue(new SentEmail(email, subject, htmlMessage, textMessage));
        return Task.CompletedTask;
    }

    public List<SentEmail> To(string email) =>
        _sent.Where(e => string.Equals(e.To, email, StringComparison.OrdinalIgnoreCase)).ToList();

    public SentEmail? Find(string email, string subjectContains) =>
        To(email).LastOrDefault(e => e.Subject.Contains(subjectContains, StringComparison.OrdinalIgnoreCase));
}

// A configurable AI: returns a Low analysis by default, counts its calls and keeps the inputs it received
public class FakeGeminiHealthClient : IGeminiHealthClient
{
    private int _calls;
    private readonly ConcurrentQueue<string> _inputs = new();

    public int Calls => Volatile.Read(ref _calls);
    public string? LastInput => _inputs.LastOrDefault();

    // What the fake "AI" answers
    public string RiskLevel { get; set; } = "Low";
    public double RiskScore { get; set; } = 0.1;

    public Task<GeminiHealthResult> AnalyzeAsync(string inputJson, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _calls);
        _inputs.Enqueue(inputJson);

        return Task.FromResult(new GeminiHealthResult
        {
            Success = true,
            ModelName = "fake-model",
            Analysis = new GeminiAnalysis
            {
                OverallStatus = "Good",
                RiskLevel = RiskLevel,
                RiskScore = RiskScore,
                Summary = "Fake analysis.",
                Trend = "Stable",
                Urgency = "Routine",
                Recommendations = new List<string> { "Keep going." },
                SuggestedMedications = new List<GeminiSuggestedMedication>(),
                WarningSigns = new List<string>(),
                ShouldContactDoctor = false
            }
        });
    }

    public int AgeInLastInput()
    {
        using var document = JsonDocument.Parse(LastInput!);
        return document.RootElement.GetProperty("patient").GetProperty("age").GetInt32();
    }
}
