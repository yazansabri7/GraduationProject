using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class ReadingManagementTests
{
    private readonly ApiFixture _api;

    public ReadingManagementTests(ApiFixture api) => _api = api;

    private async Task<int> AddReadingAsync(TestUser patient, int systolic = 120, int diastolic = 80)
    {
        var response = await patient.Client.PostAsJsonAsync("/api/Readings/my", new { systolic, diastolic });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return _api.Query(db => db.Readings.Where(r => r.PatientId == patient.PatientId).OrderByDescending(r => r.Id).Select(r => r.Id).First());
    }

    private static async Task<JsonElement> ReadingAsync(TestUser patient, int id)
    {
        var json = await (await patient.Client.GetAsync("/api/Readings/my?pageSize=200")).ReadJsonAsync();
        return json.GetProperty("data").EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == id);
    }

    [Fact]
    public async Task Patient_CanUpdateTheirOwnReading()
    {
        var patient = await _api.CreatePatientAsync();
        var id = await AddReadingAsync(patient);

        var update = await patient.Client.PatchAsJsonAsync($"/api/Readings/my/{id}", new { systolic = 130, diastolic = 85, glucoseLevel = 101.5 });
        var reading = await ReadingAsync(patient, id);

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(130, reading.GetProperty("bloodPressure").GetProperty("systolic").GetInt32());
        Assert.Equal(85, reading.GetProperty("bloodPressure").GetProperty("diastolic").GetInt32());
        Assert.Equal(101.5, reading.GetProperty("glucoseReading").GetProperty("glucoseLevel").GetDouble());
    }

    [Theory]
    [InlineData("{\"systolic\":130,\"diastolic\":130}", "Diastolic must be lower than systolic.")]
    [InlineData("{\"systolic\":130}", "Both systolic and diastolic are required for a blood pressure reading.")]
    public async Task UpdatingAReading_WithInvalidPressure_Is400(string body, string message)
    {
        var patient = await _api.CreatePatientAsync();
        var id = await AddReadingAsync(patient);

        var response = await patient.Client.PatchAsync($"/api/Readings/my/{id}", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(message, (await response.ReadJsonAsync()).Message());
        Assert.Equal(120, (await ReadingAsync(patient, id)).GetProperty("bloodPressure").GetProperty("systolic").GetInt32());
    }

    [Fact]
    public async Task UpdatingAReading_WithOutOfRangeValues_Is400InTheValidationShape()
    {
        var patient = await _api.CreatePatientAsync();
        var id = await AddReadingAsync(patient);

        var response = await patient.Client.PatchAsJsonAsync($"/api/Readings/my/{id}", new { systolic = 501, diastolic = 0, glucoseLevel = 5000 });
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Validation failed", json.Message());
        Assert.Equal(3, json.GetProperty("errors").GetArrayLength());
    }

    [Fact]
    public async Task AddingAReading_WithNothingOrOutOfRangeValues_Is400()
    {
        var patient = await _api.CreatePatientAsync();

        var empty = await patient.Client.PostAsJsonAsync("/api/Readings/my", new { });
        var outOfRange = await patient.Client.PostAsJsonAsync("/api/Readings/my", new { glucoseLevel = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("No valid readings provided", (await empty.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, outOfRange.StatusCode);
        Assert.Equal("Validation failed", (await outOfRange.ReadJsonAsync()).Message());
    }

    [Fact]
    public async Task Patient_CanDeleteTheirOwnReading_AndAMissingOneIs400()
    {
        var patient = await _api.CreatePatientAsync();
        var id = await AddReadingAsync(patient);

        var delete = await patient.Client.DeleteAsync($"/api/Readings/my/{id}");
        var again = await patient.Client.DeleteAsync($"/api/Readings/my/{id}");

        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        Assert.False(_api.Query(db => db.Readings.Any(r => r.Id == id)));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task Patient_CannotUpdateOrDeleteAnotherPatientsReading()
    {
        var owner = await _api.CreatePatientAsync();
        var intruder = await _api.CreatePatientAsync();
        var id = await AddReadingAsync(owner);

        var update = await intruder.Client.PatchAsJsonAsync($"/api/Readings/my/{id}", new { systolic = 200, diastolic = 100 });
        var delete = await intruder.Client.DeleteAsync($"/api/Readings/my/{id}");

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        Assert.Equal("Reading not found", (await update.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
        Assert.Equal(120, (await ReadingAsync(owner, id)).GetProperty("bloodPressure").GetProperty("systolic").GetInt32());
    }

    [Fact]
    public async Task Readings_AreNotVisibleToADoctorWhoIsNotLinked()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await AddReadingAsync(patient);

        var response = await doctor.Client.GetAsync($"/api/Readings/patient/{patient.PatientId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Doctor is not assigned to this patient", (await response.ReadJsonAsync()).Message());
    }

    [Fact]
    public async Task ReadingEndpoints_NeedTheRightRole()
    {
        var patient = await _api.CreatePatientAsync();
        var doctor = await _api.CreateDoctorAsync();
        var anonymous = _api.CreateClient();
        var body = new { systolic = 120, diastolic = 80 };

        foreach (var client in new[] { doctor.Client })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/Readings/my")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/Readings/my", body)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync("/api/Readings/my/1", body)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/Readings/my/1")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync($"/api/Readings/patient/{patient.PatientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Readings/my")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/Readings/my", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PatchAsJsonAsync("/api/Readings/my/1", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync("/api/Readings/my/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Readings/patient/1")).StatusCode);
    }
}
