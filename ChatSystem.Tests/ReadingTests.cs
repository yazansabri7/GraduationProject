using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class ReadingTests
{
    private readonly ApiFixture _api;

    public ReadingTests(ApiFixture api) => _api = api;

    private static Task<HttpResponseMessage> AddAsync(TestUser patient, object body) =>
        patient.Client.PostAsJsonAsync("/api/Readings/my", body);

    private static async Task<List<int>> SystolicValuesAsync(TestUser patient, string query)
    {
        var json = await (await patient.Client.GetAsync($"/api/Readings/my{query}")).ReadJsonAsync();
        return json.GetProperty("data").EnumerateArray()
            .Select(r => r.GetProperty("bloodPressure").GetProperty("systolic").GetInt32()).ToList();
    }

    [Fact]
    public async Task AValidReading_IsAccepted()
    {
        var patient = await _api.CreatePatientAsync();

        var response = await AddAsync(patient, new { systolic = 120, diastolic = 80, glucoseLevel = 95.5 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.ReadJsonAsync()).Success());
        Assert.Single(await SystolicValuesAsync(patient, ""));
    }

    [Fact]
    public async Task OnlyOneOfSystolicAndDiastolic_IsRejected()
    {
        var patient = await _api.CreatePatientAsync();

        var onlySystolic = await AddAsync(patient, new { systolic = 120 });
        var onlyDiastolic = await AddAsync(patient, new { diastolic = 80 });

        Assert.Equal(HttpStatusCode.BadRequest, onlySystolic.StatusCode);
        Assert.Equal("Both systolic and diastolic are required for a blood pressure reading.", (await onlySystolic.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, onlyDiastolic.StatusCode);
        Assert.Empty(await SystolicValuesAsync(patient, ""));
    }

    [Theory]
    [InlineData(80, 80)]
    [InlineData(70, 90)]
    public async Task DiastolicNotLowerThanSystolic_IsRejected(int systolic, int diastolic)
    {
        var patient = await _api.CreatePatientAsync();

        var response = await AddAsync(patient, new { systolic, diastolic });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Diastolic must be lower than systolic.", (await response.ReadJsonAsync()).Message());
    }

    [Fact]
    public async Task Readings_AreNewestFirst_AndPaged()
    {
        var patient = await _api.CreatePatientAsync();
        foreach (var systolic in new[] { 111, 112, 113, 114, 115 })
        {
            await AddAsync(patient, new { systolic, diastolic = 70 });
        }

        Assert.Equal(new[] { 115, 114, 113, 112, 111 }, await SystolicValuesAsync(patient, ""));
        Assert.Equal(new[] { 115, 114 }, await SystolicValuesAsync(patient, "?pageSize=2"));
        Assert.Equal(new[] { 113, 112 }, await SystolicValuesAsync(patient, "?page=2&pageSize=2"));
        Assert.Equal(new[] { 111 }, await SystolicValuesAsync(patient, "?page=3&pageSize=2"));
        Assert.Equal(HttpStatusCode.BadRequest, (await patient.Client.GetAsync("/api/Readings/my?pageSize=500")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await patient.Client.GetAsync("/api/Readings/my?page=0")).StatusCode);
    }

    [Fact]
    public async Task TheLinkedDoctor_SeesTheReadingsNewestFirst_WithTheSamePaging()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        foreach (var systolic in new[] { 121, 122, 123 })
        {
            await AddAsync(patient, new { systolic, diastolic = 70 });
        }

        var json = await (await doctor.Client.GetAsync($"/api/Readings/patient/{patient.PatientId}?pageSize=2")).ReadJsonAsync();
        var values = json.GetProperty("data").EnumerateArray().Select(r => r.GetProperty("bloodPressure").GetProperty("systolic").GetInt32());

        Assert.Equal(new[] { 123, 122 }, values);
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.Client.GetAsync($"/api/Readings/patient/{patient.PatientId}?pageSize=500")).StatusCode);
    }
}
