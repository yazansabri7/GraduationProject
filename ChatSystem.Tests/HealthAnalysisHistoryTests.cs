using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class HealthAnalysisHistoryTests
{
    private readonly ApiFixture _api;

    public HealthAnalysisHistoryTests(ApiFixture api) => _api = api;

    private static async Task AnalyzeOnceAsync(TestUser patient)
    {
        await patient.Client.PostAsJsonAsync("/api/Readings/my", new { systolic = 120, diastolic = 80 });
        var response = await patient.Client.PostAsync("/api/HealthAnalysis/my/analyze", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Patient_SeesTheirAnalysisHistory()
    {
        var patient = await _api.CreatePatientAsync();
        var empty = await (await patient.Client.GetAsync("/api/HealthAnalysis/my/history")).ReadJsonAsync();
        await AnalyzeOnceAsync(patient);

        var history = await (await patient.Client.GetAsync("/api/HealthAnalysis/my/history?take=5")).ReadJsonAsync();

        Assert.Empty(empty.GetProperty("data").EnumerateArray());
        var item = Assert.Single(history.GetProperty("data").EnumerateArray());
        Assert.Equal("Low", item.GetProperty("riskLevel").GetString());
        Assert.Equal(1, item.GetProperty("readingsAnalyzed").GetInt32());
        Assert.EndsWith("Z", item.GetProperty("createdAt").GetString());
    }

    [Fact]
    public async Task History_IsOnlyForTheOwnerOfTheAnalyses()
    {
        var patient = await _api.CreatePatientAsync();
        var other = await _api.CreatePatientAsync();
        await AnalyzeOnceAsync(patient);

        var othersHistory = await (await other.Client.GetAsync("/api/HealthAnalysis/my/history")).ReadJsonAsync();

        Assert.Empty(othersHistory.GetProperty("data").EnumerateArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task History_WithAnInvalidTake_Is400(int take)
    {
        var patient = await _api.CreatePatientAsync();
        var doctor = await _api.CreateDoctorAsync();
        await _api.LinkAsync(patient, doctor);

        var own = await patient.Client.GetAsync($"/api/HealthAnalysis/my/history?take={take}");
        var byDoctor = await doctor.Client.GetAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/history?take={take}");

        Assert.Equal(HttpStatusCode.BadRequest, own.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, byDoctor.StatusCode);
    }

    [Fact]
    public async Task ALinkedDoctor_SeesThePatientsHistory_ButOnlyWhileLinked()
    {
        var doctor = await _api.CreateDoctorAsync();
        var stranger = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        await AnalyzeOnceAsync(patient);

        var linked = await (await doctor.Client.GetAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/history")).ReadJsonAsync();
        var notLinked = await stranger.Client.GetAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/history");
        await patient.Client.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}");
        var afterUnlink = await doctor.Client.GetAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/history");

        Assert.Single(linked.GetProperty("data").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, notLinked.StatusCode);
        Assert.Equal("You are not assigned to this patient", (await notLinked.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, afterUnlink.StatusCode);
    }

    [Fact]
    public async Task AnalysisEndpoints_NeedTheRightRole()
    {
        var patient = await _api.CreatePatientAsync();
        var doctor = await _api.CreateDoctorAsync();
        var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.PostAsync("/api/HealthAnalysis/my/analyze", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.GetAsync("/api/HealthAnalysis/my/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PostAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/analyze", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/HealthAnalysis/my/analyze", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/HealthAnalysis/my/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/HealthAnalysis/patient/1/analyze", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/HealthAnalysis/patient/1/history")).StatusCode);
    }
}
