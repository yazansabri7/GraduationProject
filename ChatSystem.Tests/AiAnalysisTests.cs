using ChatSystem.DAL.Models;
using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class AiAnalysisTests
{
    private readonly ApiFixture _api;

    public AiAnalysisTests(ApiFixture api) => _api = api;

    private static Task<HttpResponseMessage> AddReadingAsync(TestUser patient, int systolic, int diastolic) =>
        patient.Client.PostAsJsonAsync("/api/Readings/my", new { systolic, diastolic });

    private static Task<HttpResponseMessage> AnalyzeAsync(TestUser patient, bool force = false) =>
        patient.Client.PostAsync($"/api/HealthAnalysis/my/analyze?force={force.ToString().ToLower()}", null);

    [Fact]
    public async Task NoReadings_IsRejected_WithoutCallingTheAi()
    {
        var patient = await _api.CreatePatientAsync();
        var calls = _api.Gemini.Calls;

        var response = await AnalyzeAsync(patient);
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("No readings to analyze", json.Message());
        Assert.Equal(calls, _api.Gemini.Calls);
    }

    [Fact]
    public async Task FirstCallSucceeds_TheSecondIsCached_AndTheAiIsCalledOnce()
    {
        var patient = await _api.CreatePatientAsync();
        await AddReadingAsync(patient, 120, 80);
        var calls = _api.Gemini.Calls;

        var first = await (await AnalyzeAsync(patient)).ReadJsonAsync();
        var second = await (await AnalyzeAsync(patient)).ReadJsonAsync();

        Assert.True(first.Success());
        Assert.Equal("Analysis completed successfully", first.Message());
        Assert.False(first.GetProperty("data").GetProperty("isCached").GetBoolean());
        Assert.Equal("Low", first.GetProperty("data").GetProperty("riskLevel").GetString());
        Assert.True(second.Success());
        Assert.True(second.GetProperty("data").GetProperty("isCached").GetBoolean());
        Assert.Equal(calls + 1, _api.Gemini.Calls);
    }

    [Fact]
    public async Task ForceWithinAMinute_ReturnsTheCachedResultWithTheWaitMessage()
    {
        var patient = await _api.CreatePatientAsync();
        await AddReadingAsync(patient, 120, 80);
        await AnalyzeAsync(patient);
        var calls = _api.Gemini.Calls;

        var forced = await (await AnalyzeAsync(patient, force: true)).ReadJsonAsync();

        Assert.True(forced.Success());
        Assert.Equal("Please wait a minute before requesting a new analysis", forced.Message());
        Assert.True(forced.GetProperty("data").GetProperty("isCached").GetBoolean());
        Assert.Equal(calls, _api.Gemini.Calls);
    }

    [Fact]
    public async Task ACriticalReading_OverridesALowAnswer_AndNotifiesTheLinkedDoctor()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        await AddReadingAsync(patient, 185, 125);
        _api.Gemini.RiskLevel = "Low";

        var json = await (await AnalyzeAsync(patient)).ReadJsonAsync();

        var data = json.GetProperty("data");
        Assert.Equal("High", data.GetProperty("riskLevel").GetString());
        Assert.True(data.GetProperty("safetyOverrideApplied").GetBoolean());
        var notifications = await _api.NotificationsOfTypeAsync(doctor.Client, NotificationType.CriticalReading);
        Assert.Single(notifications);
        Assert.Equal("High risk alert", notifications[0].GetProperty("title").GetString());
        Assert.Contains(patient.FullName, notifications[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task ADoctor_CanAnalyzeOnlyTheirOwnPatients()
    {
        var linkedDoctor = await _api.CreateDoctorAsync();
        var strangerDoctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, linkedDoctor);
        await AddReadingAsync(patient, 120, 80);
        var calls = _api.Gemini.Calls;

        var rejected = await strangerDoctor.Client.PostAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/analyze", null);
        var allowed = await linkedDoctor.Client.PostAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/analyze", null);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal("You are not assigned to this patient", (await rejected.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(calls + 1, _api.Gemini.Calls);
    }

    [Fact]
    public async Task TheAiInput_UsesTheAgeComputedFromTheDateOfBirth()
    {
        var patient = await _api.CreatePatientAsync(age: 99, dateOfBirth: "2000-01-01");
        await AddReadingAsync(patient, 120, 80);

        await AnalyzeAsync(patient);

        var today = DateTime.UtcNow.Date;
        var expected = today.Year - 2000;
        if (new DateTime(2000, 1, 1) > today.AddYears(-expected)) expected--;
        Assert.NotEqual(99, expected);
        Assert.Equal(expected, _api.Gemini.AgeInLastInput());
    }
}
