using ChatSystem.BLL.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ChatSystem.BLL.Services
{
    public class GeminiHealthClient : IGeminiHealthClient
    {
        private const string SystemInstruction = """
You are a clinical decision-support assistant inside a patient-monitoring app. You analyze a patient's most
recent vital readings (blood pressure in mmHg, glucose in mg/dL) and return a structured assessment.
You do NOT replace a doctor.
Readings are ordered oldest -> newest (1 to 5 readings). Base the assessment mainly on the MOST RECENT reading
and use older ones for the trend. If fewer than 3 readings, trend = "InsufficientData".
BP: Normal <120/<80 | Elevated 120-129/<80 | Stage1 130-139 or 80-89 | Stage2 >=140 or >=90 | Crisis >=180 or >=120 | Low <90 or <60.
Glucose: Severe low <54 | Low <70 | Normal 70-140 | High 141-250 | Very high >250 | Critical >=300.
Risk: High = crisis/critical/severe-low in the latest reading or a dangerous worsening trend;
Medium = Stage2, low BP, low glucose, glucose >180; Low = normal or mildly elevated.
riskScore: Low 0.0-0.33, Medium 0.34-0.66, High 0.67-1.0. Consider age, BMI and current medications.
Medications: suggest only general classes or well-known options, NEVER doses; do not duplicate current medications;
mention interactions in notes; return an empty list if the values are normal; always frame them as
"to be discussed with your doctor"; never tell the patient to start, stop or change a medication alone.
Urgency: Emergency / Urgent (High) / Soon (Medium) / Routine (Low). shouldContactDoctor = true for Medium and High.
warningSigns = symptoms that require the emergency room immediately.
Respond ONLY with JSON matching the schema. Write all text in the requested outputLanguage,
in simple, calm, patient-friendly wording. The summary is 2-3 sentences.
""";

        private const string ResponseSchemaJson = """
{ "type":"OBJECT","properties":{
 "overallStatus":{"type":"STRING","enum":["Good","Stable","NeedsAttention","Critical"]},
 "riskLevel":{"type":"STRING","enum":["Low","Medium","High"]},
 "riskScore":{"type":"NUMBER"},
 "summary":{"type":"STRING"},
 "bloodPressureAssessment":{"type":"STRING"},
 "glucoseAssessment":{"type":"STRING"},
 "trend":{"type":"STRING","enum":["Improving","Stable","Worsening","InsufficientData"]},
 "urgency":{"type":"STRING","enum":["Routine","Soon","Urgent","Emergency"]},
 "recommendations":{"type":"ARRAY","items":{"type":"STRING"}},
 "suggestedMedications":{"type":"ARRAY","items":{"type":"OBJECT","properties":{
    "name":{"type":"STRING"},"purpose":{"type":"STRING"},"notes":{"type":"STRING"}},"required":["name","purpose"]}},
 "warningSigns":{"type":"ARRAY","items":{"type":"STRING"}},
 "shouldContactDoctor":{"type":"BOOLEAN"},
 "disclaimer":{"type":"STRING"}},
 "required":["overallStatus","riskLevel","riskScore","summary","trend","urgency","recommendations",
             "suggestedMedications","warningSigns","shouldContactDoctor","disclaimer"] }
""";

        private const string ConfigErrorMessage = "AI service configuration error";
        private const string BusyMessage = "AI service is busy, try again later";
        private const string UnavailableMessage = "AI service is currently unavailable";
        private const string InvalidResponseMessage = "The AI service returned an unexpected response, please try again.";

        private static readonly TimeSpan QuotaCooldown = TimeSpan.FromSeconds(60);   // 429
        private static readonly TimeSpan NotFoundCooldown = TimeSpan.FromHours(1);   // 404

        // model name -> UTC time until which the model is skipped (shared across requests)
        private static readonly ConcurrentDictionary<string, DateTime> ModelCooldowns =
            new(StringComparer.OrdinalIgnoreCase);

        private enum FailureKind { Unavailable, Busy }

        // Result != null -> final answer (success, or a "stop" such as a configuration error)
        // Result == null -> this model failed, move on to the next one
        private sealed record ModelAttempt(GeminiHealthResult? Result, FailureKind Failure);

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;
        private readonly GeminiOptions _options;
        private readonly ILogger<GeminiHealthClient> _logger;

        public GeminiHealthClient(
            HttpClient httpClient,
            IOptions<GeminiOptions> options,
            ILogger<GeminiHealthClient> logger)
        {
            _httpClient = httpClient;
            _options = options.Value;
            _logger = logger;
        }

        public async Task<GeminiHealthResult> AnalyzeAsync(
            string inputJson,
            CancellationToken cancellationToken = default)
        {
            var models = _options.GetModels();
            if (models.Count == 0)
            {
                _logger.LogError("Gemini is not configured: no models found in Gemini:Models (or Gemini:Model).");
                return Fail(ConfigErrorMessage, string.Empty);
            }

            if (string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                _logger.LogError("Gemini API key is not configured. Set Gemini:ApiKey via user secrets or the Gemini__ApiKey environment variable.");
                return Fail(ConfigErrorMessage, models[0]);
            }

            // Skip models that recently returned 429/404; if all are cooling down, try them all anyway
            var now = DateTime.UtcNow;
            var candidates = models
                .Where(m => !(ModelCooldowns.TryGetValue(m, out var until) && until > now))
                .ToList();
            if (candidates.Count == 0)
            {
                _logger.LogWarning("All Gemini models are in cooldown; trying them all anyway.");
                candidates = models;
            }

            var body = BuildRequestBody(inputJson);
            var lastFailure = FailureKind.Unavailable;

            // Total time budget for the whole call, linked to the caller's token (client disconnect)
            var totalSeconds = _options.TotalTimeoutSeconds > 0 ? _options.TotalTimeoutSeconds : 45;
            using var totalCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            totalCts.CancelAfter(TimeSpan.FromSeconds(totalSeconds));

            foreach (var model in candidates)
            {
                var attempt = await TryModelAsync(model, body, totalCts.Token, cancellationToken);
                if (attempt.Result is not null)
                {
                    return attempt.Result;
                }

                lastFailure = attempt.Failure;
            }

            _logger.LogError("All Gemini models failed. Models tried: {Models}", string.Join(", ", candidates));
            return Fail(lastFailure == FailureKind.Busy ? BusyMessage : UnavailableMessage, candidates[^1]);
        }

        // totalToken: total budget (also fires when the caller cancels); cancellationToken: the caller's own token
        private async Task<ModelAttempt> TryModelAsync(
            string model, string body, CancellationToken totalToken, CancellationToken cancellationToken)
        {
            var perAttempt = TimeSpan.FromSeconds(_options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 20);
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";

            for (var attempt = 1; attempt <= 2; attempt++)
            {
                // Caller disconnected: stop immediately (propagates OperationCanceledException, no fallback)
                cancellationToken.ThrowIfCancellationRequested();

                // Total budget used up: do not start another attempt or retry
                if (totalToken.IsCancellationRequested)
                {
                    _logger.LogWarning(
                        "Gemini total time budget expired before calling model {Model}; stopping.", model);
                    return new ModelAttempt(Fail(UnavailableMessage, model), FailureKind.Unavailable);
                }

                try
                {
                    using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(totalToken);
                    attemptCts.CancelAfter(perAttempt);

                    using var request = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(body, Encoding.UTF8, "application/json")
                    };
                    request.Headers.Add("x-goog-api-key", _options.ApiKey);

                    using var response = await _httpClient.SendAsync(request, attemptCts.Token);
                    var responseText = await response.Content.ReadAsStringAsync(attemptCts.Token);
                    var status = (int)response.StatusCode;

                    if (response.IsSuccessStatusCode)
                    {
                        var parsed = ParseResponse(responseText, model);
                        if (parsed.Success)
                        {
                            ModelCooldowns.TryRemove(model, out _);
                            return new ModelAttempt(parsed, FailureKind.Unavailable);
                        }

                        _logger.LogWarning(
                            "Gemini model {Model} returned an empty, blocked or invalid response (status {StatusCode}); falling back to the next model.",
                            model, status);
                        return new ModelAttempt(null, FailureKind.Unavailable);
                    }

                    // 5xx: retry the same model once after 1 second, then fall back
                    if (status >= 500)
                    {
                        if (attempt == 1)
                        {
                            _logger.LogWarning(
                                "Gemini model {Model} returned {StatusCode}; retrying the same model once after 1 second. Body: {Body}",
                                model, status, Truncate(responseText));
                            await Task.Delay(TimeSpan.FromSeconds(1), totalToken);
                            continue;
                        }

                        _logger.LogWarning(
                            "Gemini model {Model} returned {StatusCode} again; falling back to the next model. Body: {Body}",
                            model, status, Truncate(responseText));
                        return new ModelAttempt(null, FailureKind.Unavailable);
                    }

                    switch (response.StatusCode)
                    {
                        // Bad request / bad key: every other model would fail the same way, so stop
                        case HttpStatusCode.BadRequest:
                        case HttpStatusCode.Forbidden:
                        case HttpStatusCode.Unauthorized:
                            _logger.LogError(
                                "Gemini model {Model} returned {StatusCode} (bad API key or bad request); not trying other models. Body: {Body}",
                                model, status, Truncate(responseText));
                            return new ModelAttempt(Fail(ConfigErrorMessage, model), FailureKind.Unavailable);

                        case HttpStatusCode.TooManyRequests:
                            ModelCooldowns[model] = DateTime.UtcNow.Add(QuotaCooldown);
                            _logger.LogWarning(
                                "Gemini model {Model} returned 429 (quota / rate limit); skipping it for {Seconds}s and falling back to the next model. Body: {Body}",
                                model, (int)QuotaCooldown.TotalSeconds, Truncate(responseText));
                            return new ModelAttempt(null, FailureKind.Busy);

                        case HttpStatusCode.NotFound:
                            ModelCooldowns[model] = DateTime.UtcNow.Add(NotFoundCooldown);
                            _logger.LogWarning(
                                "Gemini model {Model} returned 404 (not found or deprecated); skipping it for 1 hour and falling back to the next model. Body: {Body}",
                                model, Truncate(responseText));
                            return new ModelAttempt(null, FailureKind.Unavailable);

                        default:
                            _logger.LogWarning(
                                "Gemini model {Model} returned unexpected status {StatusCode}; falling back to the next model. Body: {Body}",
                                model, status, Truncate(responseText));
                            return new ModelAttempt(null, FailureKind.Unavailable);
                    }
                }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    // Not the caller: either the total budget expired or this attempt timed out
                    if (totalToken.IsCancellationRequested)
                    {
                        _logger.LogWarning(ex,
                            "Gemini total time budget expired while calling model {Model}; stopping.", model);
                        return new ModelAttempt(Fail(UnavailableMessage, model), FailureKind.Unavailable);
                    }

                    _logger.LogWarning(ex,
                        "Gemini model {Model} timed out after {Seconds}s; falling back to the next model.",
                        model, _options.TimeoutSeconds);
                    return new ModelAttempt(null, FailureKind.Unavailable);
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning(ex,
                        "Gemini model {Model} failed due to a network error; falling back to the next model.",
                        model);
                    return new ModelAttempt(null, FailureKind.Unavailable);
                }
            }

            return new ModelAttempt(null, FailureKind.Unavailable);
        }

        private static string BuildRequestBody(string inputJson)
        {
            var payload = new JsonObject
            {
                ["systemInstruction"] = new JsonObject
                {
                    ["parts"] = new JsonArray(new JsonObject { ["text"] = SystemInstruction })
                },
                ["contents"] = new JsonArray(new JsonObject
                {
                    ["role"] = "user",
                    ["parts"] = new JsonArray(new JsonObject { ["text"] = inputJson })
                }),
                ["generationConfig"] = new JsonObject
                {
                    ["temperature"] = 0.2,
                    ["responseMimeType"] = "application/json",
                    ["responseSchema"] = JsonNode.Parse(ResponseSchemaJson)
                }
            };

            return payload.ToJsonString();
        }

        private GeminiHealthResult ParseResponse(string responseText, string model)
        {
            try
            {
                var root = JsonNode.Parse(responseText);
                var parts = root?["candidates"]?[0]?["content"]?["parts"]?.AsArray();

                if (parts is null)
                {
                    _logger.LogError(
                        "Gemini response had no candidate content (blocked or empty). Body: {Body}",
                        Truncate(responseText));
                    return Fail(InvalidResponseMessage, model);
                }

                var text = new StringBuilder();
                foreach (var part in parts)
                {
                    var partText = part?["text"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(partText))
                    {
                        text.Append(partText);
                    }
                }

                if (text.Length == 0)
                {
                    _logger.LogError("Gemini response text was empty. Body: {Body}", Truncate(responseText));
                    return Fail(InvalidResponseMessage, model);
                }

                var analysis = JsonSerializer.Deserialize<GeminiAnalysis>(text.ToString(), JsonOptions);
                if (analysis is null)
                {
                    _logger.LogError("Gemini response could not be deserialized. Text: {Text}", Truncate(text.ToString()));
                    return Fail(InvalidResponseMessage, model);
                }

                return new GeminiHealthResult
                {
                    Success = true,
                    Analysis = analysis,
                    ModelName = model
                };
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
                _logger.LogError(ex, "Failed to parse Gemini response. Body: {Body}", Truncate(responseText));
                return Fail(InvalidResponseMessage, model);
            }
        }

        private static GeminiHealthResult Fail(string message, string model) => new()
        {
            Success = false,
            ErrorMessage = message,
            ModelName = model
        };

        private static string Truncate(string value, int max = 1000) =>
            value.Length <= max ? value : value[..max] + "...";
    }
}
